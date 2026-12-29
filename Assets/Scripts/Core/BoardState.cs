// ============================================================================
// ШАГ 3 ИЗ 7. Состояние доски.
//
// Это «единственный источник правды» об игре: где какая фигура, чей ход,
// какие рокировки ещё разрешены. Обрати внимание на то, чего здесь НЕТ:
//   - нет "using UnityEngine" — класс ничего не знает про движок;
//   - нет картинок, координат на экране, анимаций.
//
// Это и есть принцип «состояние отдельно от картинки». Благодаря ему:
//   - логику можно проверить тестами без запуска Unity (папка Tests);
//   - мультиплеер сводится к пересылке этого состояния между клиентами;
//   - ту же логику можно перенести в Unreal, поменяв только отрисовку.
// ============================================================================

using System;

namespace Chess.Core
{
    // sealed — от класса нельзя наследоваться. Мы не планируем наследников,
    // и компилятор будет это гарантировать.
    public sealed class BoardState
    {
        // КАК НУМЕРУЮТСЯ КЛЕТКИ.
        // Доска 8x8 хранится в одномерном массиве из 64 элементов:
        //
        //     индекс = горизонталь * 8 + вертикаль
        //
        // Вертикаль (file): 0 = a, 1 = b, ... 7 = h.
        // Горизонталь (rank): 0 = первая (там стоят белые), 7 = восьмая.
        // Значит a1 = 0, h1 = 7, a2 = 8, e2 = 12, e4 = 28, h8 = 63.
        //
        // Обратное преобразование:
        //     вертикаль   = индекс % 8   (остаток от деления)
        //     горизонталь = индекс / 8   (целочисленное деление)
        private readonly Piece[] squares = new Piece[64];

        // Чей сейчас ход.
        public PieceColor SideToMove { get; private set; }

        // Права на рокировку. Они теряются навсегда, когда король или
        // соответствующая ладья делают ход (или ладью съедают).
        public bool WhiteCanCastleKingSide { get; private set; }
        public bool WhiteCanCastleQueenSide { get; private set; }
        public bool BlackCanCastleKingSide { get; private set; }
        public bool BlackCanCastleQueenSide { get; private set; }

        // Клетка, на которую можно взять «на проходе», или -1, если такой нет.
        // Она существует ровно один ход — сразу после двойного шага пешки.
        public int EnPassantSquare { get; private set; } = -1;

        // ИНДЕКСАТОР: позволяет писать board[28] вместо board.squares[28].
        // Только чтение: менять доску снаружи можно лишь через ApplyMove.
        public Piece this[int square] => squares[square];

        // ---------------------------------------------------------------
        // Создание позиций
        // ---------------------------------------------------------------

        // Начальная расстановка. FEN — стандартная текстовая запись шахматной
        // позиции; мы используем её и здесь, и в тестах.
        public const string InitialFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

        public static BoardState CreateInitial()
        {
            return FromFen(InitialFen);
        }

        // Разбор строки FEN. Пример: "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq -"
        //   часть 1 — фигуры по горизонталям, начиная с ВОСЬМОЙ; цифра = столько пустых клеток;
        //             заглавная буква = белая фигура, строчная = чёрная;
        //   часть 2 — чей ход (w или b);
        //   часть 3 — права на рокировку (K, Q — белые; k, q — чёрные; "-" — никаких);
        //   часть 4 — клетка взятия на проходе или "-".
        public static BoardState FromFen(string fen)
        {
            var board = new BoardState();
            string[] parts = fen.Split(' ');

            int rank = 7; // FEN начинается с восьмой горизонтали
            int file = 0;
            foreach (char c in parts[0])
            {
                if (c == '/')
                {
                    rank--;
                    file = 0;
                }
                else if (char.IsDigit(c))
                {
                    file += c - '0'; // символ '3' превращаем в число 3
                }
                else
                {
                    PieceColor color = char.IsUpper(c) ? PieceColor.White : PieceColor.Black;
                    board.squares[rank * 8 + file] = new Piece(TypeFromLetter(c), color);
                    file++;
                }
            }

            board.SideToMove = parts[1] == "w" ? PieceColor.White : PieceColor.Black;

            // Contains проверяет, есть ли символ в строке.
            board.WhiteCanCastleKingSide = parts[2].Contains("K");
            board.WhiteCanCastleQueenSide = parts[2].Contains("Q");
            board.BlackCanCastleKingSide = parts[2].Contains("k");
            board.BlackCanCastleQueenSide = parts[2].Contains("q");

            board.EnPassantSquare = parts[3] == "-" ? -1 : SquareFromName(parts[3]);
            return board;
        }

        private static PieceType TypeFromLetter(char c)
        {
            switch (char.ToLowerInvariant(c))
            {
                case 'p': return PieceType.Pawn;
                case 'n': return PieceType.Knight;
                case 'b': return PieceType.Bishop;
                case 'r': return PieceType.Rook;
                case 'q': return PieceType.Queen;
                case 'k': return PieceType.King;
                default: throw new ArgumentException("Неизвестная фигура в FEN: " + c);
            }
        }

        // Полная независимая копия доски.
        // Нужна генератору ходов: он пробует ход на копии и смотрит,
        // не остался ли король под шахом. Оригинал при этом не трогается.
        public BoardState Clone()
        {
            var copy = new BoardState();
            Array.Copy(squares, copy.squares, 64);
            copy.SideToMove = SideToMove;
            copy.WhiteCanCastleKingSide = WhiteCanCastleKingSide;
            copy.WhiteCanCastleQueenSide = WhiteCanCastleQueenSide;
            copy.BlackCanCastleKingSide = BlackCanCastleKingSide;
            copy.BlackCanCastleQueenSide = BlackCanCastleQueenSide;
            copy.EnPassantSquare = EnPassantSquare;
            return copy;
        }

        // ---------------------------------------------------------------
        // Применение хода
        // ---------------------------------------------------------------

        // ВАЖНО: метод НЕ проверяет, разрешён ли ход. Он доверяет тому, кто его вызвал.
        // Проверкой занимается MoveGenerator, а вызывает ApplyMove только ChessGame
        // (и сам генератор — на копии доски).
        // Одна функция — одна ответственность.
        public void ApplyMove(Move move)
        {
            Piece piece = squares[move.From];

            // 1. Обычная часть: фигура уходит с одной клетки и встаёт на другую.
            //    Если там стояла чужая фигура, она просто затирается — это и есть взятие.
            squares[move.From] = Piece.Empty;
            squares[move.To] = piece;

            // 2. Особые случаи.
            if (move.Kind == MoveKind.EnPassant)
            {
                // Побитая пешка стоит не на клетке назначения, а «позади» неё:
                // на одну горизонталь ближе к нашей стороне.
                int capturedSquare = piece.Color == PieceColor.White ? move.To - 8 : move.To + 8;
                squares[capturedSquare] = Piece.Empty;
            }
            else if (move.Kind == MoveKind.Castling)
            {
                // Король уже переставлен выше. Осталось перенести ладью через него.
                int rank = move.To / 8;
                bool kingSide = move.To % 8 == 6; // король встал на вертикаль g — короткая рокировка
                int rookFrom = rank * 8 + (kingSide ? 7 : 0);
                int rookTo = rank * 8 + (kingSide ? 5 : 3);
                squares[rookTo] = squares[rookFrom];
                squares[rookFrom] = Piece.Empty;
            }

            if (move.Promotion != PieceType.None)
            {
                // Превращение: та же клетка, тот же цвет, новый тип.
                // Вот где окупается «одна структура вместо шести классов».
                squares[move.To] = new Piece(move.Promotion, piece.Color);
            }

            // 3. Обновляем права на рокировку.
            if (piece.Type == PieceType.King)
            {
                if (piece.Color == PieceColor.White)
                {
                    WhiteCanCastleKingSide = false;
                    WhiteCanCastleQueenSide = false;
                }
                else
                {
                    BlackCanCastleKingSide = false;
                    BlackCanCastleQueenSide = false;
                }
            }

            // Если с угловой клетки кто-то ушёл или на неё кто-то пришёл,
            // исходной ладьи там больше нет — право на рокировку пропадает.
            // Эта проверка покрывает сразу и ход ладьёй, и её взятие.
            if (move.From == 0 || move.To == 0) WhiteCanCastleQueenSide = false;  // a1
            if (move.From == 7 || move.To == 7) WhiteCanCastleKingSide = false;   // h1
            if (move.From == 56 || move.To == 56) BlackCanCastleQueenSide = false; // a8
            if (move.From == 63 || move.To == 63) BlackCanCastleKingSide = false;  // h8

            // 4. Клетка взятия на проходе: это клетка, которую пешка перепрыгнула,
            //    то есть ровно посередине между From и To.
            EnPassantSquare = move.Kind == MoveKind.DoublePawnPush ? (move.From + move.To) / 2 : -1;

            // 5. Передаём ход сопернику.
            SideToMove = SideToMove.Opposite();
        }

        // ---------------------------------------------------------------
        // Вспомогательные функции для имён клеток
        // ---------------------------------------------------------------

        // 28 -> "e4"
        public static string SquareName(int square)
        {
            char file = (char)('a' + square % 8);
            char rank = (char)('1' + square / 8);
            // $"..." — интерполированная строка: значения в фигурных скобках подставляются в текст.
            return $"{file}{rank}";
        }

        // "e4" -> 28
        public static int SquareFromName(string name)
        {
            int file = name[0] - 'a';
            int rank = name[1] - '1';
            return rank * 8 + file;
        }
    }
}
