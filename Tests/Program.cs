// ============================================================================
// ШАГ 7 ИЗ 7. Тесты ядра.
//
// Это обычная консольная программа на .NET. Она подключает файлы из
// Assets/Scripts/Core и проверяет правила БЕЗ запуска Unity. Такое возможно
// только потому, что ядро не зависит от движка.
//
// Запуск из папки проекта:   dotnet run --project Tests
//
// Главная проверка называется PERFT. Идея: из заданной позиции перебрать ВСЕ
// возможные партии на глубину N полуходов и посчитать их количество.
// Правильные числа давно известны и опубликованы. Если наш генератор ошибается
// хоть в одном правиле (рокировка, взятие на проходе, шах), число не сойдётся.
// ============================================================================

using System;
using Chess.Core;

int failed = 0;

// Начальная позиция.
Check("perft старт, глубина 1", Perft(BoardState.CreateInitial(), 1), 20);
Check("perft старт, глубина 2", Perft(BoardState.CreateInitial(), 2), 400);
Check("perft старт, глубина 3", Perft(BoardState.CreateInitial(), 3), 8902);
Check("perft старт, глубина 4", Perft(BoardState.CreateInitial(), 4), 197281);

// Позиция «Kiwipete»: специально подобрана так, чтобы в ней встречались
// рокировки в обе стороны, взятия на проходе, превращения и связки.
const string kiwipete = "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1";
Check("perft Kiwipete, глубина 1", Perft(BoardState.FromFen(kiwipete), 1), 48);
Check("perft Kiwipete, глубина 2", Perft(BoardState.FromFen(kiwipete), 2), 2039);
Check("perft Kiwipete, глубина 3", Perft(BoardState.FromFen(kiwipete), 3), 97862);

// Позиция с превращениями и шахами при превращении.
const string promotions = "r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1";
Check("perft превращения, глубина 1", Perft(BoardState.FromFen(promotions), 1), 6);
Check("perft превращения, глубина 2", Perft(BoardState.FromFen(promotions), 2), 264);
Check("perft превращения, глубина 3", Perft(BoardState.FromFen(promotions), 3), 9467);

// «Дурацкий мат»: самая короткая партия с матом. Проверяем ChessGame целиком.
var game = new ChessGame();
int changes = 0;
game.Changed += () => changes++;
Play(game, "f2", "f3");
Play(game, "e7", "e5");
Play(game, "g2", "g4");
Play(game, "d8", "h4");
Check("дурацкий мат: статус", game.Status == GameStatus.Checkmate ? 1 : 0, 1);
Check("дурацкий мат: победили чёрные", game.Winner == PieceColor.Black ? 1 : 0, 1);
Check("событие Changed сработало на каждый ход", changes, 4);
Check("после мата ходить нельзя", game.TryMakeMove(Sq("a2"), Sq("a3")) ? 1 : 0, 0);

// Недопустимый ход должен быть отклонён.
var game2 = new ChessGame();
Check("ладья не прыгает через пешку", game2.TryMakeMove(Sq("a1"), Sq("a4")) ? 1 : 0, 0);
Check("нельзя ходить чужой фигурой", game2.TryMakeMove(Sq("e7"), Sq("e5")) ? 1 : 0, 0);

// Пат: у чёрных нет ходов, но шаха нет.
var stalemate = BoardState.FromFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1");
Check("пат: ходов нет", MoveGenerator.GenerateLegalMoves(stalemate).Count, 0);
Check("пат: шаха нет", MoveGenerator.IsInCheck(stalemate, PieceColor.Black) ? 1 : 0, 0);

// --- Бот ---

// Мат в один ход: Ra8#. Средний и сложный уровни обязаны его найти.
var mateInOne = BoardState.FromFen("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1");
Check("бот (средний) ставит мат в один ход", BotMove(mateInOne, BotLevel.Medium) == "a1a8" ? 1 : 0, 1);
Check("бот (сложный) ставит мат в один ход", BotMove(mateInOne, BotLevel.Hard) == "a1a8" ? 1 : 0, 1);

// Ферзь стоит под боем пешки: его надо забрать.
var hangingQueen = BoardState.FromFen("4k3/8/8/3q4/4P3/8/8/4K3 w - - 0 1");
Check("бот (средний) берёт ферзя", BotMove(hangingQueen, BotLevel.Medium) == "e4d5" ? 1 : 0, 1);
Check("бот (сложный) берёт ферзя", BotMove(hangingQueen, BotLevel.Hard) == "e4d5" ? 1 : 0, 1);

// В позиции без ходов бот возвращает null.
Check("бот без ходов возвращает null", ChessBot.ChooseMove(stalemate, BotLevel.Hard, new Random(1)) is null ? 1 : 0, 1);

// Партия «лёгкий против среднего»: каждый ход бота должен быть принят ядром.
var botGame = new ChessGame();
var rng = new Random(1);
int rejected = 0;
for (int ply = 0; ply < 200; ply++)
{
    BotLevel level = ply % 2 == 0 ? BotLevel.Easy : BotLevel.Medium;
    Move? move = ChessBot.ChooseMove(botGame.Board, level, rng);
    if (move is null)
    {
        break;
    }

    if (!botGame.TryMakeMove(move.Value.From, move.Value.To, move.Value.Promotion))
    {
        rejected++;
    }
}
Check("все ходы ботов приняты ядром", rejected, 0);

// Сколько думает сложный уровень (не проверка, а справка).
var timer = System.Diagnostics.Stopwatch.StartNew();
ChessBot.ChooseMove(BoardState.CreateInitial(), BotLevel.Hard, new Random(1));
long startMs = timer.ElapsedMilliseconds;
timer.Restart();
ChessBot.ChooseMove(BoardState.FromFen("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1"), BotLevel.Hard, new Random(1));
Console.WriteLine($"Сложный бот думает: начальная позиция {startMs} мс, сложная позиция {timer.ElapsedMilliseconds} мс");

Console.WriteLine(failed == 0 ? "\nВСЕ ТЕСТЫ ПРОЙДЕНЫ" : $"\nПРОВАЛЕНО ТЕСТОВ: {failed}");
return failed == 0 ? 0 : 1;

// --- вспомогательные функции ---

// Рекурсия: количество позиций на глубине N равно сумме количеств
// на глубине N-1 после каждого возможного хода.
long Perft(BoardState board, int depth)
{
    if (depth == 0)
    {
        return 1;
    }

    long nodes = 0;
    foreach (Move move in MoveGenerator.GenerateLegalMoves(board))
    {
        BoardState next = board.Clone();
        next.ApplyMove(move);
        nodes += Perft(next, depth - 1);
    }

    return nodes;
}

void Check(string name, long actual, long expected)
{
    bool ok = actual == expected;
    if (!ok)
    {
        failed++;
    }

    Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}: получено {actual}, ожидалось {expected}");
}

string BotMove(BoardState board, BotLevel level)
{
    Move? move = ChessBot.ChooseMove(board, level, new Random(1));
    return move is null ? "" : move.Value.ToString();
}

int Sq(string name) => BoardState.SquareFromName(name);

void Play(ChessGame g, string from, string to)
{
    if (!g.TryMakeMove(Sq(from), Sq(to)))
    {
        throw new InvalidOperationException($"Ход {from}{to} отклонён");
    }
}
