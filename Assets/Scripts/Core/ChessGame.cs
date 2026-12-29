// ============================================================================
// ШАГ 5 ИЗ 7. Партия.
//
// ChessGame — «дирижёр»: он владеет доской, следит за очерёдностью,
// определяет шах, мат и пат и умеет начать партию заново.
// В Unreal эту роль играет GameMode (а в мультиплеере — ещё и GameState).
//
// Это ЕДИНСТВЕННЫЙ класс ядра, с которым общается слой Unity.
// Картинка не трогает BoardState и MoveGenerator напрямую — только через него.
// Такой класс называют ФАСАДОМ: одна простая дверь в сложную подсистему.
// ============================================================================

using System;
using System.Collections.Generic;

namespace Chess.Core
{
    public enum GameStatus
    {
        Playing,   // обычная игра
        Check,     // шах: король под боем, но ходы есть
        Checkmate, // мат: король под боем и ходов нет
        Stalemate  // пат: король НЕ под боем, но ходов нет — ничья
    }

    public sealed class ChessGame
    {
        // "{ get; private set; }" — читать может кто угодно, менять только сам класс.
        public BoardState Board { get; private set; }
        public GameStatus Status { get; private set; }

        // "Move?" — это Nullable<Move>: либо ход, либо null.
        // До первого хода в партии последнего хода нет.
        public Move? LastMove { get; private set; }

        // Кто победил. Имеет смысл только при Status == Checkmate:
        // мат получил тот, чья сейчас очередь, значит победил соперник.
        public PieceColor Winner => Board.SideToMove.Opposite();

        // Разрешённые ходы считаем один раз после каждого хода и запоминаем (кэшируем),
        // чтобы не пересчитывать их на каждый клик и каждый кадр отрисовки.
        private List<Move> legalMoves;

        // СОБЫТИЕ. Это способ сказать «у меня что-то изменилось», не зная, кто слушает.
        // Картинка подписывается на него и перерисовывается.
        // Ядро при этом по-прежнему ничего не знает про Unity.
        // В мультиплеере в этом же месте клиенты получали бы обновление от сервера.
        public event Action Changed;

        public ChessGame()
        {
            Restart();
        }

        public void Restart()
        {
            Board = BoardState.CreateInitial();
            LastMove = null;
            Refresh();
        }

        // Все ходы фигуры, стоящей на клетке. Нужно, чтобы подсветить их на доске.
        public List<Move> GetLegalMovesFrom(int square)
        {
            var result = new List<Move>();
            foreach (Move move in legalMoves)
            {
                if (move.From == square)
                {
                    result.Add(move);
                }
            }

            return result;
        }

        // Попытка сделать ход. Возвращает true, если ход принят.
        //
        // Игрок сообщает только «откуда» и «куда». Мы НЕ доверяем этим данным,
        // а ищем подходящий ход среди разрешённых. Если не нашли — отказ.
        // В мультиплеере именно этот метод выполнялся бы на СЕРВЕРЕ:
        // клиент просит, сервер проверяет и решает.
        public bool TryMakeMove(int from, int to, PieceType promotion = PieceType.Queen)
        {
            if (Status == GameStatus.Checkmate || Status == GameStatus.Stalemate)
            {
                return false; // партия окончена
            }

            foreach (Move move in legalMoves)
            {
                if (move.From != from || move.To != to)
                {
                    continue;
                }

                // Для превращения пешки в списке лежат четыре хода с одинаковыми
                // From и To. Берём тот, где фигура совпадает с выбранной.
                if (move.Promotion != PieceType.None && move.Promotion != promotion)
                {
                    continue;
                }

                Board.ApplyMove(move);
                LastMove = move;
                Refresh();
                return true;
            }

            return false;
        }

        // Пересчитать ходы и статус, затем оповестить слушателей.
        private void Refresh()
        {
            legalMoves = MoveGenerator.GenerateLegalMoves(Board);
            bool inCheck = MoveGenerator.IsInCheck(Board, Board.SideToMove);

            // Вся логика окончания партии умещается в четыре строки,
            // потому что генератор уже отдал нам только ЛЕГАЛЬНЫЕ ходы.
            if (legalMoves.Count == 0)
            {
                Status = inCheck ? GameStatus.Checkmate : GameStatus.Stalemate;
            }
            else
            {
                Status = inCheck ? GameStatus.Check : GameStatus.Playing;
            }

            // "?." — вызвать, только если подписчики есть. Иначе при отсутствии
            // слушателей мы получили бы NullReferenceException.
            Changed?.Invoke();
        }
    }
}
