// ============================================================================
// ШАГ 4 ИЗ 7. Генератор и валидатор ходов. Самый большой файл проекта.
//
// Здесь собраны ВСЕ правила шахмат. Класс static: у него нет собственных данных,
// это просто набор функций «дай доску — получишь ответ».
//
// Работа идёт в два этапа:
//   1) ПСЕВДОЛЕГАЛЬНЫЕ ходы — фигура физически может так пойти,
//      но мы ещё не проверили, не подставляет ли это своего короля;
//   2) ЛЕГАЛЬНЫЕ ходы — из псевдолегальных выбрасываем те,
//      после которых свой король оказывается под боем.
//
// Кто кого вызывает (это стоит уметь нарисовать по памяти):
//
//   ChessGame ──> GenerateLegalMoves
//                    ├──> GeneratePseudoLegalMoves ──> AddPawnMoves / AddJumpMoves / AddSlidingMoves / AddCastlingMoves
//                    └──> для каждого хода: Clone + ApplyMove + IsInCheck ──> IsSquareAttacked
// ============================================================================

using System.Collections.Generic;

namespace Chess.Core
{
    public static class MoveGenerator
    {
        // Смещения записаны парами (по вертикали, по горизонтали).
        // (int, int) — это КОРТЕЖ: способ хранить два значения вместе без отдельного класса.
        //
        // Почему не просто «+8, -1, +9» к индексу клетки? Потому что на краю доски
        // такое сложение «заворачивает» фигуру на другую сторону: с h1 (7) шаг +1
        // даёт a2 (8). Работая с вертикалью и горизонталью отдельно, мы легко
        // проверяем выход за край.

        private static readonly (int df, int dr)[] KnightJumps =
        {
            (1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)
        };

        // Прямые направления — для ладьи.
        private static readonly (int df, int dr)[] StraightDirections =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1)
        };

        // Диагонали — для слона.
        private static readonly (int df, int dr)[] DiagonalDirections =
        {
            (1, 1), (1, -1), (-1, 1), (-1, -1)
        };

        // Все восемь направлений — для ферзя и короля.
        private static readonly (int df, int dr)[] AllDirections =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)
        };

        private static readonly PieceType[] PromotionChoices =
        {
            PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight
        };

        // ---------------------------------------------------------------
        // ГЛАВНАЯ ФУНКЦИЯ: все разрешённые ходы для стороны, чья очередь.
        // ---------------------------------------------------------------
        public static List<Move> GenerateLegalMoves(BoardState board)
        {
            var pseudoLegal = new List<Move>(64);
            GeneratePseudoLegalMoves(board, pseudoLegal);

            var legal = new List<Move>(pseudoLegal.Count);
            PieceColor mover = board.SideToMove;

            foreach (Move move in pseudoLegal)
            {
                // Самый простой и надёжный способ проверить ход: сделать его
                // на КОПИИ доски и посмотреть, цел ли наш король.
                // Это не самый быстрый способ (сильные движки так не делают),
                // но его легко понять и в нём трудно ошибиться.
                BoardState copy = board.Clone();
                copy.ApplyMove(move);

                if (!IsInCheck(copy, mover))
                {
                    legal.Add(move);
                }
            }

            return legal;
        }

        // Стоит ли король указанного цвета под шахом.
        public static bool IsInCheck(BoardState board, PieceColor color)
        {
            int kingSquare = FindKing(board, color);
            return IsSquareAttacked(board, kingSquare, color.Opposite());
        }

        private static int FindKing(BoardState board, PieceColor color)
        {
            for (int square = 0; square < 64; square++)
            {
                Piece piece = board[square];
                if (piece.Type == PieceType.King && piece.Color == color)
                {
                    return square;
                }
            }

            return -1; // в корректной позиции сюда не попадаем: король есть всегда
        }

        // ---------------------------------------------------------------
        // ЭТАП 1: псевдолегальные ходы
        // ---------------------------------------------------------------

        // Результат складываем в список, который передал вызывающий,
        // вместо создания нового — так меньше лишних выделений памяти.
        private static void GeneratePseudoLegalMoves(BoardState board, List<Move> moves)
        {
            for (int square = 0; square < 64; square++)
            {
                Piece piece = board[square];

                // Пропускаем пустые клетки и чужие фигуры.
                if (piece.IsEmpty || piece.Color != board.SideToMove)
                {
                    continue;
                }

                // Вот здесь и живёт «разница между фигурами»: не в шести классах,
                // а в одном switch. Обрати внимание, как мало уникального кода:
                // конь и король — «прыгуны», слон, ладья и ферзь — «скользящие»,
                // отличаются только набором направлений.
                switch (piece.Type)
                {
                    case PieceType.Pawn:
                        AddPawnMoves(board, square, piece.Color, moves);
                        break;
                    case PieceType.Knight:
                        AddJumpMoves(board, square, piece.Color, KnightJumps, moves);
                        break;
                    case PieceType.Bishop:
                        AddSlidingMoves(board, square, piece.Color, DiagonalDirections, moves);
                        break;
                    case PieceType.Rook:
                        AddSlidingMoves(board, square, piece.Color, StraightDirections, moves);
                        break;
                    case PieceType.Queen:
                        AddSlidingMoves(board, square, piece.Color, AllDirections, moves);
                        break;
                    case PieceType.King:
                        AddJumpMoves(board, square, piece.Color, AllDirections, moves);
                        AddCastlingMoves(board, piece.Color, moves);
                        break;
                }
            }
        }

        // «Прыгуны» (конь и король): проверяем фиксированный набор клеток,
        // фигуры на пути не мешают.
        private static void AddJumpMoves(BoardState board, int from, PieceColor color,
            (int df, int dr)[] offsets, List<Move> moves)
        {
            int file = from % 8;
            int rank = from / 8;

            foreach ((int df, int dr) in offsets)
            {
                int newFile = file + df;
                int newRank = rank + dr;

                if (!IsOnBoard(newFile, newRank))
                {
                    continue;
                }

                int to = newRank * 8 + newFile;
                Piece target = board[to];

                // Можно идти на пустую клетку или бить чужую фигуру. Свою бить нельзя.
                if (target.IsEmpty || target.Color != color)
                {
                    moves.Add(new Move(from, to));
                }
            }
        }

        // «Скользящие» (слон, ладья, ферзь): идём по лучу, пока не упрёмся.
        private static void AddSlidingMoves(BoardState board, int from, PieceColor color,
            (int df, int dr)[] directions, List<Move> moves)
        {
            foreach ((int df, int dr) in directions)
            {
                int file = from % 8 + df;
                int rank = from / 8 + dr;

                while (IsOnBoard(file, rank))
                {
                    int to = rank * 8 + file;
                    Piece target = board[to];

                    if (target.IsEmpty)
                    {
                        moves.Add(new Move(from, to)); // свободно — идём дальше по лучу
                    }
                    else
                    {
                        if (target.Color != color)
                        {
                            moves.Add(new Move(from, to)); // чужая фигура — бьём
                        }

                        break; // в любом случае дальше фигуры луч не идёт
                    }

                    file += df;
                    rank += dr;
                }
            }
        }

        // Пешка — самая сложная фигура: ходит и бьёт по-разному,
        // имеет двойной первый ход, взятие на проходе и превращение.
        private static void AddPawnMoves(BoardState board, int from, PieceColor color, List<Move> moves)
        {
            int file = from % 8;
            int rank = from / 8;

            // Белые пешки идут «вверх» (горизонталь растёт), чёрные — «вниз».
            int direction = color == PieceColor.White ? 1 : -1;
            int startRank = color == PieceColor.White ? 1 : 6;
            int promotionRank = color == PieceColor.White ? 7 : 0;

            int nextRank = rank + direction;

            // Ход вперёд на одну клетку — только если она пуста.
            int oneStep = nextRank * 8 + file;
            if (board[oneStep].IsEmpty)
            {
                AddPawnMove(from, oneStep, promotionRank, moves);

                // Двойной ход — только со стартовой горизонтали и если обе клетки пусты.
                // Он вложен в предыдущий if, потому что перепрыгивать фигуру нельзя.
                if (rank == startRank)
                {
                    int twoSteps = (rank + 2 * direction) * 8 + file;
                    if (board[twoSteps].IsEmpty)
                    {
                        moves.Add(new Move(from, twoSteps, MoveKind.DoublePawnPush));
                    }
                }
            }

            // Взятия по диагонали: влево (-1) и вправо (+1).
            for (int df = -1; df <= 1; df += 2)
            {
                int captureFile = file + df;
                if (captureFile < 0 || captureFile > 7)
                {
                    continue;
                }

                int to = nextRank * 8 + captureFile;
                Piece target = board[to];

                if (!target.IsEmpty && target.Color != color)
                {
                    AddPawnMove(from, to, promotionRank, moves);
                }
                else if (to == board.EnPassantSquare)
                {
                    // Взятие на проходе: клетка назначения пуста,
                    // а бьём пешку, которая только что через неё перепрыгнула.
                    moves.Add(new Move(from, to, MoveKind.EnPassant));
                }
            }
        }

        // Если пешка дошла до последней горизонтали, вместо одного хода
        // добавляем четыре — по одному на каждую фигуру для превращения.
        private static void AddPawnMove(int from, int to, int promotionRank, List<Move> moves)
        {
            if (to / 8 == promotionRank)
            {
                foreach (PieceType promotion in PromotionChoices)
                {
                    moves.Add(new Move(from, to, MoveKind.Normal, promotion));
                }
            }
            else
            {
                moves.Add(new Move(from, to));
            }
        }

        // Рокировка разрешена, если одновременно:
        //   1) право на неё не потеряно (король и ладья не ходили);
        //   2) между королём и ладьёй пусто;
        //   3) король сейчас не под шахом;
        //   4) король не проходит через битую клетку и не встаёт на неё.
        private static void AddCastlingMoves(BoardState board, PieceColor color, List<Move> moves)
        {
            bool white = color == PieceColor.White;
            int rankStart = white ? 0 : 56; // индекс клетки a1 или a8
            int kingSquare = rankStart + 4; // e1 или e8
            PieceColor enemy = color.Opposite();

            bool canKingSide = white ? board.WhiteCanCastleKingSide : board.BlackCanCastleKingSide;
            bool canQueenSide = white ? board.WhiteCanCastleQueenSide : board.BlackCanCastleQueenSide;

            // Короткая рокировка: король идёт e -> g, клетки f и g должны быть пусты.
            if (canKingSide
                && board[rankStart + 5].IsEmpty
                && board[rankStart + 6].IsEmpty
                && !IsSquareAttacked(board, kingSquare, enemy)
                && !IsSquareAttacked(board, rankStart + 5, enemy)
                && !IsSquareAttacked(board, rankStart + 6, enemy))
            {
                moves.Add(new Move(kingSquare, rankStart + 6, MoveKind.Castling));
            }

            // Длинная рокировка: король идёт e -> c. Пустыми должны быть b, c и d,
            // но под боем не должны быть только клетки пути короля: e, d, c.
            // Клетка b может быть под ударом — через неё проходит только ладья.
            if (canQueenSide
                && board[rankStart + 1].IsEmpty
                && board[rankStart + 2].IsEmpty
                && board[rankStart + 3].IsEmpty
                && !IsSquareAttacked(board, kingSquare, enemy)
                && !IsSquareAttacked(board, rankStart + 3, enemy)
                && !IsSquareAttacked(board, rankStart + 2, enemy))
            {
                moves.Add(new Move(kingSquare, rankStart + 2, MoveKind.Castling));
            }
        }

        // ---------------------------------------------------------------
        // ЭТАП 2: проверка, бьётся ли клетка
        // ---------------------------------------------------------------

        // Идея «от обратного»: вместо того чтобы перебирать все фигуры соперника
        // и смотреть, куда они бьют, встаём на проверяемую клетку и смотрим
        // ИЗ НЕЁ во все стороны. Если на расстоянии хода коня стоит вражеский
        // конь — клетка бита конём. И так для каждого типа фигур.
        public static bool IsSquareAttacked(BoardState board, int square, PieceColor attacker)
        {
            int file = square % 8;
            int rank = square / 8;

            // Пешки. Белая пешка бьёт «вверх», значит атакующая белая пешка
            // стоит на горизонталь НИЖЕ проверяемой клетки (для чёрных наоборот).
            int pawnRank = rank - (attacker == PieceColor.White ? 1 : -1);
            if (HasPiece(board, file - 1, pawnRank, PieceType.Pawn, attacker)
                || HasPiece(board, file + 1, pawnRank, PieceType.Pawn, attacker))
            {
                return true;
            }

            // Кони.
            foreach ((int df, int dr) in KnightJumps)
            {
                if (HasPiece(board, file + df, rank + dr, PieceType.Knight, attacker))
                {
                    return true;
                }
            }

            // Вражеский король на соседней клетке.
            foreach ((int df, int dr) in AllDirections)
            {
                if (HasPiece(board, file + df, rank + dr, PieceType.King, attacker))
                {
                    return true;
                }
            }

            // Скользящие фигуры: по прямым — ладья или ферзь, по диагоналям — слон или ферзь.
            return IsAttackedAlongRays(board, file, rank, StraightDirections, PieceType.Rook, attacker)
                || IsAttackedAlongRays(board, file, rank, DiagonalDirections, PieceType.Bishop, attacker);
        }

        private static bool IsAttackedAlongRays(BoardState board, int file, int rank,
            (int df, int dr)[] directions, PieceType slider, PieceColor attacker)
        {
            foreach ((int df, int dr) in directions)
            {
                int f = file + df;
                int r = rank + dr;

                while (IsOnBoard(f, r))
                {
                    Piece piece = board[r * 8 + f];

                    if (!piece.IsEmpty)
                    {
                        // Первая встреченная фигура на луче. Если это вражеский
                        // «скользящий» нужного типа или ферзь — клетка бита.
                        // В любом случае луч на ней заканчивается.
                        if (piece.Color == attacker
                            && (piece.Type == slider || piece.Type == PieceType.Queen))
                        {
                            return true;
                        }

                        break;
                    }

                    f += df;
                    r += dr;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------
        // Мелкие помощники
        // ---------------------------------------------------------------

        private static bool IsOnBoard(int file, int rank)
        {
            return file >= 0 && file < 8 && rank >= 0 && rank < 8;
        }

        private static bool HasPiece(BoardState board, int file, int rank, PieceType type, PieceColor color)
        {
            if (!IsOnBoard(file, rank))
            {
                return false;
            }

            Piece piece = board[rank * 8 + file];
            return piece.Type == type && piece.Color == color;
        }
    }
}
