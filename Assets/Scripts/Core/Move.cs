// ============================================================================
// ШАГ 2 ИЗ 7. Ход.
//
// Ход — это тоже просто данные: откуда, куда и что в нём особенного.
// Сам ход ничего не делает. Его СОЗДАЁТ MoveGenerator, а ПРИМЕНЯЕТ BoardState.
// ============================================================================

namespace Chess.Core
{
    // Большинство ходов обычные, но четыре вида требуют особой обработки на доске.
    // Мы помечаем их заранее, при генерации, чтобы BoardState.ApplyMove
    // не приходилось заново угадывать, что это за ход.
    public enum MoveKind : byte
    {
        Normal,         // обычный ход или взятие
        DoublePawnPush, // пешка шагнула на две клетки (после этого возможно взятие на проходе)
        EnPassant,      // взятие на проходе: бьём пешку, которой НЕТ на клетке назначения
        Castling        // рокировка: кроме короля двигается ещё и ладья
    }

    public readonly struct Move
    {
        // Клетки нумеруются числами от 0 до 63. Как именно — смотри BoardState.cs.
        public readonly int From;
        public readonly int To;
        public readonly MoveKind Kind;

        // Во что превращается пешка, дошедшая до края. Для остальных ходов — None.
        public readonly PieceType Promotion;

        // Параметры со значением по умолчанию (= MoveKind.Normal) можно не указывать
        // при вызове: new Move(12, 28) создаст обычный ход без превращения.
        public Move(int from, int to, MoveKind kind = MoveKind.Normal, PieceType promotion = PieceType.None)
        {
            From = from;
            To = to;
            Kind = kind;
            Promotion = promotion;
        }

        // Переопределяем ToString, чтобы в отладчике и в логах ход выглядел
        // как "e2e4", а не как "Chess.Core.Move".
        public override string ToString()
        {
            string text = BoardState.SquareName(From) + BoardState.SquareName(To);
            switch (Promotion)
            {
                case PieceType.Queen: return text + "q";
                case PieceType.Rook: return text + "r";
                case PieceType.Bishop: return text + "b";
                case PieceType.Knight: return text + "n";
                default: return text;
            }
        }
    }
}
