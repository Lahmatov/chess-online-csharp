// ============================================================================
// ДОПОЛНЕНИЕ К ЯДРУ. Бот.
//
// Бот — это функция: получает позицию, возвращает ход. Он не знает ни про сайт,
// ни про Unity и пользуется теми же кирпичиками, что и остальное ядро:
// MoveGenerator даёт разрешённые ходы, BoardState.Clone + ApplyMove позволяют
// «мысленно» сделать ход и посмотреть, что получится.
//
// Три уровня отличаются только тем, НАСКОЛЬКО ДАЛЕКО бот смотрит вперёд
// и КАК он оценивает позицию:
//
//   Лёгкий   — случайный разрешённый ход. Не думает вообще.
//   Средний  — смотрит на 2 полухода (свой ход и ответ соперника),
//              считает только материал. Не зевает фигуры в один ход.
//   Сложный  — смотрит на 4 полухода, кроме материала учитывает расположение фигур.
//
// Алгоритм называется МИНИМАКС: «я выбираю лучший для себя ход, считая,
// что соперник в ответ выберет лучший для себя». Его ускоренная версия —
// АЛЬФА-БЕТА ОТСЕЧЕНИЕ — даёт тот же ответ, но не досматривает варианты,
// которые уже заведомо хуже найденного.
// ============================================================================

using System;
using System.Collections.Generic;

namespace Chess.Core
{
    public enum BotLevel
    {
        Easy,
        Medium,
        Hard
    }

    public static class ChessBot
    {
        // Оценка «мат». Должна быть намного больше любой суммы фигур на доске.
        private const int MateScore = 100000;

        // «Бесконечность» для начальных границ поиска. Больше любой возможной оценки.
        private const int Infinity = 1000000;

        // Выбрать ход за сторону, чья сейчас очередь.
        // Возвращает null, если ходов нет (мат или пат).
        //
        // Генератор случайных чисел передаётся снаружи, а не создаётся здесь:
        // так в тестах можно передать new Random(1) и получать одинаковый результат.
        public static Move? ChooseMove(BoardState board, BotLevel level, Random random)
        {
            List<Move> moves = MoveGenerator.GenerateLegalMoves(board);
            if (moves.Count == 0)
            {
                return null;
            }

            // Перемешиваем, чтобы среди одинаково хороших ходов бот выбирал разные
            // и партии не повторялись слово в слово.
            Shuffle(moves, random);

            if (level == BotLevel.Easy)
            {
                return moves[0];
            }

            int depth = level == BotLevel.Medium ? 2 : 4;
            bool positional = level == BotLevel.Hard;

            OrderMoves(board, moves);

            Move bestMove = moves[0];
            int bestScore = -Infinity;

            foreach (Move move in moves)
            {
                BoardState next = board.Clone();
                next.ApplyMove(move);

                // Минус перед Search: оценка всегда считается «с точки зрения того,
                // чей ход». После нашего хода ходит соперник, и то, что хорошо ему,
                // ровно настолько же плохо нам. Этот приём называется НЕГАМАКС:
                // он позволяет написать одну функцию вместо двух («мой ход» и «его ход»).
                int score = -Search(next, depth - 1, -Infinity, -bestScore, positional);

                if (score > bestScore)
                {
                    bestScore = score;
                    bestMove = move;
                }
            }

            return bestMove;
        }

        // Рекурсивный поиск. Возвращает оценку позиции с точки зрения стороны, чей ход.
        //
        // alpha — лучшее, что МЫ уже гарантированно можем получить в другой ветке.
        // beta  — лучшее, что уже гарантировал себе СОПЕРНИК.
        // Если нашли ход с оценкой >= beta, дальше можно не смотреть: соперник
        // в эту позицию нас просто не пустит, у него есть вариант получше.
        private static int Search(BoardState board, int depth, int alpha, int beta, bool positional)
        {
            // Дошли до предела глубины — оцениваем то, что видим на доске.
            if (depth == 0)
            {
                return Evaluate(board, positional);
            }

            List<Move> moves = MoveGenerator.GenerateLegalMoves(board);

            if (moves.Count == 0)
            {
                // Ходов нет: это мат (нам) или пат (ничья, оценка 0).
                // "+ depth": чем больше глубины осталось, тем РАНЬШЕ случился мат.
                // Благодаря этому бот выбирает самый быстрый мат, а не тянет время.
                return MoveGenerator.IsInCheck(board, board.SideToMove) ? -(MateScore + depth) : 0;
            }

            OrderMoves(board, moves);

            foreach (Move move in moves)
            {
                BoardState next = board.Clone();
                next.ApplyMove(move);

                // Границы меняются местами и знаками: наша alpha для соперника — это его beta.
                int score = -Search(next, depth - 1, -beta, -alpha, positional);

                if (score >= beta)
                {
                    return beta; // отсечение
                }

                if (score > alpha)
                {
                    alpha = score;
                }
            }

            return alpha;
        }

        // Сначала взятия, причём самых ценных фигур. На результат поиска порядок
        // не влияет, но альфа-бета отсекает тем больше, чем раньше встречает сильный ход.
        private static void OrderMoves(BoardState board, List<Move> moves)
        {
            moves.Sort((a, b) => PieceValue(board[b.To].Type).CompareTo(PieceValue(board[a.To].Type)));
        }

        // Статическая оценка: «кто лучше стоит», без перебора ходов.
        // Положительное число — лучше стороне, чей сейчас ход.
        private static int Evaluate(BoardState board, bool positional)
        {
            int score = 0; // считаем с точки зрения белых

            for (int square = 0; square < 64; square++)
            {
                Piece piece = board[square];
                if (piece.IsEmpty)
                {
                    continue;
                }

                int value = PieceValue(piece.Type);

                if (positional)
                {
                    value += PositionBonus(piece, square);
                }

                score += piece.Color == PieceColor.White ? value : -value;
            }

            return board.SideToMove == PieceColor.White ? score : -score;
        }

        // Классические стоимости фигур в «сотых долях пешки».
        // Король не оценивается: его потеря — это мат, он учтён отдельно.
        private static int PieceValue(PieceType type)
        {
            switch (type)
            {
                case PieceType.Pawn: return 100;
                case PieceType.Knight: return 320;
                case PieceType.Bishop: return 330;
                case PieceType.Rook: return 500;
                case PieceType.Queen: return 900;
                default: return 0;
            }
        }

        // Простая поправка за расположение. Настоящие движки используют таблицы
        // на 64 числа для каждой фигуры, здесь та же идея в виде формулы.
        private static int PositionBonus(Piece piece, int square)
        {
            int file = square % 8;
            int rank = square / 8;

            // Насколько клетка близка к центру: 0 на краю доски, 3 в центре.
            int center = Math.Min(Math.Min(file, 7 - file), Math.Min(rank, 7 - rank));

            switch (piece.Type)
            {
                case PieceType.Knight:
                case PieceType.Bishop:
                    return center * 10; // лёгкие фигуры сильнее в центре

                case PieceType.Pawn:
                    // Пешка тем ценнее, чем ближе к превращению; центральные — ещё чуть ценнее.
                    int advanced = piece.Color == PieceColor.White ? rank - 1 : 6 - rank;
                    return advanced * 5 + center * 5;

                case PieceType.King:
                    return -center * 10; // королю в центре опасно

                default:
                    return 0;
            }
        }

        // Перемешивание Фишера — Йетса: идём с конца и меняем каждый элемент
        // со случайным из тех, что стоят не правее него.
        private static void Shuffle(List<Move> moves, Random random)
        {
            for (int i = moves.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                Move temp = moves[i];
                moves[i] = moves[j];
                moves[j] = temp;
            }
        }

        // Упражнение: бот перестаёт смотреть ровно на заданной глубине, даже если
        // там идёт размен фигур («эффект горизонта»). Добавь «поиск покоя»:
        // на глубине 0 продолжай перебирать только взятия, пока они не закончатся.
    }
}
