// ============================================================================
// ОНЛАЙН, ЧАСТЬ 1. Комнаты и авторитет сервера.
//
// Здесь происходит всё «сетевое» в проекте. Схема та же, что Паша описывал
// для мультиплеера в Unreal:
//
//   1) клиент ПРОСИТ сервер сделать ход            (GameRoom.TryMove)
//   2) сервер ПРОВЕРЯЕТ ход и меняет состояние      (ChessGame.TryMakeMove)
//   3) сервер ОПОВЕЩАЕТ всех клиентов               (событие Changed)
//   4) клиенты забирают новое состояние и рисуют    (GameRoom.GetSnapshot)
//
// Состояние партии живёт ТОЛЬКО на сервере. У игроков нет своей копии доски,
// которую можно было бы подделать: браузер лишь показывает то, что прислали.
// Это называется «авторитетный сервер».
//
// Как это работает в Blazor Server: код страницы (Game.razor) выполняется
// на сервере, а с браузером связан постоянным соединением (SignalR/WebSocket).
// Поэтому два игрока — это два объекта страницы в одном процессе,
// и оба держат ссылку на один и тот же GameRoom.
// ============================================================================

using System.Collections.Concurrent;
using Chess.Core;

namespace Chess.Web.Services;

// Снимок состояния для отрисовки. record — класс, предназначенный для хранения
// данных: компилятор сам создаёт конструктор и свойства из этого списка.
//
// Зачем снимок, а не прямой доступ к ChessGame? Ходы приходят из разных потоков
// (у каждого игрока своё соединение). Если один поток рисует доску, пока другой
// её меняет, можно увидеть «полусделанный» ход. Снимок — это копия, снятая
// под замком, её можно спокойно читать сколько угодно.
public sealed record GameSnapshot(
    Piece[] Squares,
    PieceColor SideToMove,
    GameStatus Status,
    PieceColor Winner,
    Move? LastMove);

// Одна комната = одна партия.
public sealed class GameRoom
{
    private readonly ChessGame game = new ChessGame();

    // Объект-замок. Конструкция lock (gate) { ... } гарантирует, что код внутри
    // одновременно выполняет только один поток. Остальные ждут своей очереди.
    private readonly object gate = new object();

    public string Code { get; }

    // Уровень бота или null, если в комнате играют два человека.
    public BotLevel? Bot { get; }

    // Бот всегда играет чёрными, человек — белыми.
    public const PieceColor BotColor = PieceColor.Black;

    // Номер состояния: растёт на каждый ход и каждый рестарт. Нужен боту, чтобы
    // понять, что пока он думал, позиция не изменилась (см. StartBotIfNeeded).
    private int version;

    // Событие для страниц: «в комнате что-то изменилось, перерисуйтесь».
    // Знак вопроса: подписчиков может не быть, и тогда значение равно null.
    public event Action? Changed;

    public GameRoom(string code, BotLevel? bot = null)
    {
        Code = code;
        Bot = bot;
    }

    public GameSnapshot GetSnapshot()
    {
        lock (gate)
        {
            var squares = new Piece[64];
            for (int i = 0; i < 64; i++)
            {
                squares[i] = game.Board[i];
            }

            return new GameSnapshot(squares, game.Board.SideToMove, game.Status, game.Winner, game.LastMove);
        }
    }

    public List<Move> GetLegalMovesFrom(int square)
    {
        lock (gate)
        {
            return game.GetLegalMovesFrom(square);
        }
    }

    // Просьба клиента сделать ход. player — за какой цвет играет просящий.
    public bool TryMove(PieceColor player, int from, int to)
    {
        bool moved;

        lock (gate)
        {
            // Проверка, которой нет в одиночной игре: ходить можно только в свою очередь.
            // Всё остальное (правила, шах, мат) проверит ядро.
            if (game.Board.SideToMove != player)
            {
                return false;
            }

            // В комнате с ботом человек не может ходить за бота,
            // даже если откроет страницу чёрных по ссылке.
            if (Bot is not null && player == BotColor)
            {
                return false;
            }

            moved = game.TryMakeMove(from, to);
            if (moved)
            {
                version++;
            }
        }

        // Оповещаем уже ПОСЛЕ выхода из замка. Подписчики в ответ вызовут
        // GetSnapshot, который сам берёт замок; держать его во время оповещения
        // незачем, и это хорошая привычка, чтобы не получить взаимную блокировку.
        if (moved)
        {
            Changed?.Invoke();
            StartBotIfNeeded();
        }

        return moved;
    }

    public void Restart()
    {
        lock (gate)
        {
            game.Restart();
            version++;
        }

        Changed?.Invoke();
    }

    // Ход бота. Для сервера бот — такой же игрок: его ход проходит через
    // ту же проверку ChessGame.TryMakeMove и рассылается тем же событием Changed.
    private void StartBotIfNeeded()
    {
        if (Bot is null)
        {
            return;
        }

        BoardState position;
        int startedAt;

        lock (gate)
        {
            bool finished = game.Status == GameStatus.Checkmate || game.Status == GameStatus.Stalemate;
            if (finished || game.Board.SideToMove != BotColor)
            {
                return;
            }

            // Бот думает над КОПИЕЙ доски и вне замка. Сложный уровень может
            // считать заметное время, и всё это время замок был бы занят:
            // страница не смогла бы даже получить снимок для отрисовки.
            position = game.Board.Clone();
            startedAt = version;
        }

        // Task.Run запускает код в фоновом потоке, не задерживая игрока,
        // который только что сделал ход. "_ =" значит «результат задачи нам не нужен».
        _ = Task.Run(async () =>
        {
            // Небольшая пауза, чтобы ответ не появлялся мгновенно: так приятнее играть.
            Task pause = Task.Delay(500);
            Move? move = ChessBot.ChooseMove(position, Bot.Value, Random.Shared);
            await pause;

            if (move is null)
            {
                return;
            }

            bool moved;

            lock (gate)
            {
                // Пока бот думал, игрок мог нажать «Новая партия».
                // Тогда найденный ход относится к уже несуществующей позиции.
                if (version != startedAt)
                {
                    return;
                }

                moved = game.TryMakeMove(move.Value.From, move.Value.To, move.Value.Promotion);
                if (moved)
                {
                    version++;
                }
            }

            if (moved)
            {
                Changed?.Invoke();
            }
        });
    }
}

// Хранилище всех комнат. Регистрируется в Program.cs как Singleton:
// один объект на всё приложение, общий для всех игроков.
public sealed class GameRooms
{
    // ConcurrentDictionary — словарь, с которым безопасно работать из нескольких потоков.
    private readonly ConcurrentDictionary<string, GameRoom> rooms = new();

    // Буквы без похожих друг на друга (нет O и 0, I и 1), чтобы код было легко продиктовать.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    // bot: уровень бота-соперника или null для игры с человеком.
    public GameRoom Create(BotLevel? bot = null)
    {
        while (true)
        {
            // Random.Shared — общий потокобезопасный генератор случайных чисел.
            string code = new string(Random.Shared.GetItems<char>(Alphabet, 5));
            var room = new GameRoom(code, bot);

            // TryAdd вернёт false, если такой код уже занят, — тогда пробуем ещё раз.
            if (rooms.TryAdd(code, room))
            {
                return room;
            }
        }
    }

    // Найти комнату по коду. Возвращает null, если её нет.
    public GameRoom? Find(string code)
    {
        rooms.TryGetValue(code.Trim().ToUpperInvariant(), out GameRoom? room);
        return room;
    }

    // Упражнение: комнаты сейчас никогда не удаляются и живут до перезапуска сервера.
    // Добавь удаление комнат, в которых давно не было ходов.
}
