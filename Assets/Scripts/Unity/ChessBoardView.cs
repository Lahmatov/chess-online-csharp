// ============================================================================
// ШАГ 6 ИЗ 7. Слой Unity: отрисовка доски и обработка кликов.
//
// Это ЕДИНСТВЕННОЕ место проекта, где используется движок.
// Класс делает две вещи:
//   1) рисует то, что лежит в ChessGame (роль «картинки»);
//   2) превращает клики мыши в вызовы game.TryMakeMove (роль «контроллера игрока»,
//      в Unreal это был бы PlayerController).
//
// Сам он НЕ знает правил шахмат: не проверяет ходы, не определяет мат.
// Он только спрашивает ядро: «какие ходы есть у этой фигуры?» и «прими этот ход».
//
// Для отрисовки использован IMGUI (метод OnGUI). Это самый простой способ
// нарисовать интерфейс кодом, без настройки сцены и префабов. Для настоящей игры
// обычно берут uGUI или UI Toolkit, либо 3D-объекты на сцене. Замена IMGUI на них —
// хорошее упражнение: ядро при этом менять не придётся.
// ============================================================================

using System.Collections.Generic;
using Chess.Core;
using UnityEngine;

namespace Chess.Unity
{
    // MonoBehaviour — базовый класс всех скриптов Unity, которые вешаются на объекты сцены.
    // Unity сама вызывает его «магические» методы: Awake, OnDestroy, OnGUI и другие.
    public sealed class ChessBoardView : MonoBehaviour
    {
        // Цвета можно менять прямо в Инспекторе Unity: для этого поля помечены
        // [SerializeField]. Поле остаётся private для кода, но видно редактору.
        [SerializeField] private Color lightSquare = new Color(0.93f, 0.85f, 0.71f);
        [SerializeField] private Color darkSquare = new Color(0.55f, 0.37f, 0.23f);
        [SerializeField] private Color selectedColor = new Color(0.25f, 0.65f, 0.95f, 0.65f);
        [SerializeField] private Color targetColor = new Color(0.20f, 0.80f, 0.30f, 0.55f);
        [SerializeField] private Color lastMoveColor = new Color(0.95f, 0.85f, 0.20f, 0.40f);

        private ChessGame game;

        // Состояние ИНТЕРФЕЙСА (не игры!): какая клетка выбрана и куда с неё можно пойти.
        // Это важное различие. Выбранная клетка не часть шахматной позиции,
        // поэтому хранится здесь, а не в BoardState. В мультиплеере она была бы
        // у каждого клиента своя и по сети не пересылалась бы.
        private int selectedSquare = -1;
        private List<Move> targets = new List<Move>();

        // Переключатель на случай, если шрифт не содержит шахматных символов.
        private bool useLetters;

        private GUIStyle pieceStyle;
        private GUIStyle textStyle;

        // Awake вызывается один раз, когда объект появляется на сцене.
        private void Awake()
        {
            game = new ChessGame();

            // Подписка на событие: "+=" добавляет наш метод в список слушателей.
            game.Changed += OnGameChanged;
        }

        // OnDestroy вызывается при уничтожении объекта. От событий нужно отписываться,
        // иначе объект, на который кто-то ссылается, не будет удалён из памяти.
        private void OnDestroy()
        {
            game.Changed -= OnGameChanged;
        }

        // После любого изменения партии сбрасываем выбор.
        private void OnGameChanged()
        {
            selectedSquare = -1;
            targets.Clear();
        }

        // OnGUI вызывается несколько раз за кадр. В этом особенность IMGUI:
        // интерфейс не «создаётся», а заново ОПИСЫВАЕТСЯ каждый кадр.
        // Именно поэтому нам не нужно вручную синхронизировать картинку с состоянием —
        // мы каждый раз рисуем то, что прямо сейчас лежит в game.Board.
        private void OnGUI()
        {
            // Доска квадратная и занимает 80% меньшей стороны экрана.
            float boardSize = Mathf.Min(Screen.width, Screen.height) * 0.8f;
            float cell = boardSize / 8f;
            float left = (Screen.width - boardSize) / 2f;
            float top = (Screen.height - boardSize) / 2f;

            EnsureStyles(cell);

            for (int rank = 0; rank < 8; rank++)
            {
                for (int file = 0; file < 8; file++)
                {
                    int square = rank * 8 + file;

                    // У экрана ось Y направлена ВНИЗ, а первая горизонталь должна быть
                    // внизу доски. Поэтому переворачиваем: горизонталь 7 рисуем сверху.
                    var rect = new Rect(left + file * cell, top + (7 - rank) * cell, cell, cell);

                    DrawSquare(rect, square, file, rank);
                    DrawPiece(rect, game.Board[square]);

                    // Невидимая кнопка поверх клетки. GUI.Button возвращает true
                    // в том кадре, когда по ней кликнули.
                    if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
                    {
                        OnSquareClicked(square);
                    }
                }
            }

            DrawPanel(left, top, boardSize);
        }

        // ---------------------------------------------------------------
        // Обработка клика — вся «логика игрока» в одном методе
        // ---------------------------------------------------------------
        private void OnSquareClicked(int square)
        {
            // Случай 1: фигура уже выбрана, и клик пришёлся на одну из её целей — делаем ход.
            if (selectedSquare >= 0 && IsTarget(square))
            {
                // Превращение для простоты всегда в ферзя (значение параметра по умолчанию).
                // Упражнение: добавь окно выбора фигуры.
                game.TryMakeMove(selectedSquare, square);
                return; // выбор сбросится сам в OnGameChanged
            }

            // Случай 2: кликнули по своей фигуре — выбираем её и запрашиваем ходы у ядра.
            Piece piece = game.Board[square];
            if (!piece.IsEmpty && piece.Color == game.Board.SideToMove)
            {
                selectedSquare = square;
                targets = game.GetLegalMovesFrom(square);
                return;
            }

            // Случай 3: клик в пустоту или по чужой фигуре — снимаем выбор.
            selectedSquare = -1;
            targets.Clear();
        }

        private bool IsTarget(int square)
        {
            foreach (Move move in targets)
            {
                if (move.To == square)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------
        // Отрисовка
        // ---------------------------------------------------------------
        private void DrawSquare(Rect rect, int square, int file, int rank)
        {
            // Клетка тёмная, если сумма координат чётная (a1 = 0 + 0 — тёмная).
            bool dark = (file + rank) % 2 == 0;
            Fill(rect, dark ? darkSquare : lightSquare);

            // Подсветки рисуются полупрозрачным цветом поверх клетки.
            if (game.LastMove.HasValue
                && (game.LastMove.Value.From == square || game.LastMove.Value.To == square))
            {
                Fill(rect, lastMoveColor);
            }

            if (square == selectedSquare)
            {
                Fill(rect, selectedColor);
            }
            else if (IsTarget(square))
            {
                Fill(rect, targetColor);
            }
        }

        private void DrawPiece(Rect rect, Piece piece)
        {
            if (piece.IsEmpty)
            {
                return;
            }

            string symbol = useLetters ? LetterFor(piece.Type) : GlyphFor(piece.Type);
            bool white = piece.Color == PieceColor.White;

            // Сначала рисуем «тень» контрастным цветом со сдвигом, затем саму фигуру.
            // Так белые фигуры видны на светлых клетках, а чёрные — на тёмных.
            float shift = Mathf.Max(1f, rect.width * 0.03f);
            var shadowRect = new Rect(rect.x + shift, rect.y + shift, rect.width, rect.height);

            pieceStyle.normal.textColor = white ? Color.black : new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(shadowRect, symbol, pieceStyle);

            pieceStyle.normal.textColor = white ? Color.white : Color.black;
            GUI.Label(rect, symbol, pieceStyle);
        }

        // Строка состояния над доской и кнопки под ней.
        private void DrawPanel(float left, float top, float boardSize)
        {
            float lineHeight = textStyle.fontSize * 1.6f;

            var statusRect = new Rect(left, top - lineHeight, boardSize, lineHeight);
            GUI.Label(statusRect, StatusText(), textStyle);

            float buttonY = top + boardSize + lineHeight * 0.25f;
            float buttonWidth = boardSize / 2f - 5f;

            if (GUI.Button(new Rect(left, buttonY, buttonWidth, lineHeight), "Новая партия"))
            {
                game.Restart();
            }

            string toggleText = useLetters ? "Показать значки" : "Показать буквы";
            if (GUI.Button(new Rect(left + buttonWidth + 10f, buttonY, buttonWidth, lineHeight), toggleText))
            {
                useLetters = !useLetters;
            }
        }

        // Текст статуса целиком строится из состояния игры. Сравни с ChessGame.Refresh.
        private string StatusText()
        {
            string side = game.Board.SideToMove == PieceColor.White ? "белых" : "чёрных";

            switch (game.Status)
            {
                case GameStatus.Checkmate:
                    return "Мат. Победили " + (game.Winner == PieceColor.White ? "белые" : "чёрные");
                case GameStatus.Stalemate:
                    return "Пат. Ничья";
                case GameStatus.Check:
                    return "Шах. Ход " + side;
                default:
                    return "Ход " + side;
            }
        }

        // ---------------------------------------------------------------
        // Мелкие помощники отрисовки
        // ---------------------------------------------------------------

        // Закрасить прямоугольник цветом. Texture2D.whiteTexture — встроенная
        // белая текстура 1x1; GUI.color умножает её на нужный цвет.
        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous; // возвращаем цвет, чтобы не перекрасить остальной интерфейс
        }

        // Стили создаём один раз, но размер шрифта обновляем каждый кадр:
        // размер окна может измениться.
        private void EnsureStyles(float cell)
        {
            if (pieceStyle == null)
            {
                pieceStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                textStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                textStyle.normal.textColor = Color.white;
            }

            pieceStyle.fontSize = Mathf.RoundToInt(cell * 0.7f);
            textStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(cell * 0.3f));
            GUI.skin.button.fontSize = textStyle.fontSize;
        }

        // Юникод-символы шахматных фигур. Берём «закрашенные» варианты для обоих
        // цветов, а сам цвет задаём через textColor.
        private static string GlyphFor(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return "\u265A";
                case PieceType.Queen: return "\u265B";
                case PieceType.Rook: return "\u265C";
                case PieceType.Bishop: return "\u265D";
                case PieceType.Knight: return "\u265E";
                case PieceType.Pawn: return "\u265F";
                default: return "";
            }
        }

        // Международные буквенные обозначения (конь — N, потому что K занят королём).
        private static string LetterFor(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return "K";
                case PieceType.Queen: return "Q";
                case PieceType.Rook: return "R";
                case PieceType.Bishop: return "B";
                case PieceType.Knight: return "N";
                case PieceType.Pawn: return "P";
                default: return "";
            }
        }
    }
}
