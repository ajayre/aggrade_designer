using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// A small table beside a map or on a page of its own.
    /// </summary>
    public sealed class CutSheetTable
    {
        /// <summary>Height of a row in points.</summary>
        public const float ROW_HEIGHT = 14.0f;

        /// <summary>Height of the title and column names in points.</summary>
        public const float HEAD_HEIGHT = 32.0f;

        /// <summary>Room below a table in points.</summary>
        public const float GAP = 14.0f;

        /// <summary>Text size of the title.</summary>
        private const float TITLE_SIZE = 9.5f;

        /// <summary>Text size of the rows.</summary>
        private const float ROW_SIZE = 8.0f;

        /// <summary>Text size of the column names.</summary>
        private const float COLUMN_SIZE = 7.0f;

        /// <summary>Title.</summary>
        public required string Title { get; init; }

        /// <summary>Column names, with each column's share of the width. The first column is on the left and the rest on the right.</summary>
        public required IReadOnlyList<(string Name, float Share)> Columns { get; init; }

        /// <summary>Rows of text.</summary>
        public required IReadOnlyList<string[]> Rows { get; init; }

        /// <summary>Height of the whole table with the room below it, in points.</summary>
        public float Height => HEAD_HEIGHT + (Rows.Count * ROW_HEIGHT) + GAP;

        /// <summary>
        /// Splits tables over columns of a page. A table that does not fit goes on in the next column under the same title.
        /// </summary>
        /// <param name="Tables">Tables.</param>
        /// <param name="FirstHeight">Room in the first column in points.</param>
        /// <param name="OtherHeight">Room in every other column in points.</param>
        /// <returns>Tables in each column.</returns>
        static public List<List<CutSheetTable>> Paginate
            (
            IEnumerable<CutSheetTable> Tables,
            float FirstHeight,
            float OtherHeight
            )
        {
            const int FEWEST_ROWS = 2;
            List<List<CutSheetTable>> Columns = new List<List<CutSheetTable>> { new List<CutSheetTable>() };
            float Left = FirstHeight;
            foreach (CutSheetTable Table in Tables)
            {
                int Done = 0;
                while (Done < Table.Rows.Count)
                {
                    int Remaining = Table.Rows.Count - Done;
                    int Fit = (int)((Left - HEAD_HEIGHT) / ROW_HEIGHT);
                    if (Fit < Math.Min(FEWEST_ROWS, Remaining))
                    {
                        // An empty column that is still too short takes the row anyway, so this always ends.
                        if (Left < OtherHeight || Columns[Columns.Count - 1].Count > 0)
                        {
                            Columns.Add(new List<CutSheetTable>());
                            Left = OtherHeight;
                            continue;
                        }

                        Fit = 1;
                    }

                    int Taken = Math.Min(Fit, Remaining);
                    CutSheetTable Part = new CutSheetTable
                    {
                        Title = Done == 0 ? Table.Title : Table.Title + " (continued)",
                        Columns = Table.Columns,
                        Rows = Table.Rows.Skip(Done).Take(Taken).ToList()
                    };
                    Columns[Columns.Count - 1].Add(Part);
                    Left -= Part.Height;
                    Done += Taken;
                }
            }

            return Columns;
        }

        /// <summary>
        /// Draws the table.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Ink">Fonts and colours.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width in points.</param>
        public void Draw
            (
            SKCanvas Canvas,
            CutSheetInk Ink,
            float Left,
            float Top,
            float Width
            )
        {
            const float PAD = 4.0f;
            const float TITLE_BASE = 9.0f;
            const float COLUMN_BASE = 25.0f;
            const float ROW_BASE = 9.8f;
            float Total = Columns.Sum(Column => Column.Share);
            Ink.Draw(Canvas, Title, Left, Top + TITLE_BASE, CutSheetWeight.Bold, TITLE_SIZE, CutSheetInk.Text);
            using SKPaint Heavy = CutSheetInk.Stroke(CutSheetInk.Green, 1.0f);
            using SKPaint Light = CutSheetInk.Stroke(CutSheetInk.Rule, 0.6f);
            Canvas.DrawLine(Left, Top + HEAD_HEIGHT - 2.0f, Left + Width, Top + HEAD_HEIGHT - 2.0f, Heavy);
            for (int Row = -1; Row < Rows.Count; Row++)
            {
                float X = Left;
                float RowTop = Top + HEAD_HEIGHT + (Row * ROW_HEIGHT);
                for (int Column = 0; Column < Columns.Count; Column++)
                {
                    float Room = Width * Columns[Column].Share / Total;
                    bool IsHead = Row < 0;
                    string Value = IsHead ? Columns[Column].Name : Rows[Row][Column];
                    CutSheetWeight Weight = !IsHead && Column == 0 ? CutSheetWeight.SemiBold : CutSheetWeight.Regular;
                    float Size = IsHead ? COLUMN_SIZE : ROW_SIZE;
                    SKColor Color = IsHead ? CutSheetInk.Muted : Value.StartsWith("C ", StringComparison.Ordinal) ? CutSheetInk.Cut : Value.StartsWith("F ", StringComparison.Ordinal) ? CutSheetInk.Fill : CutSheetInk.Text;
                    Ink.Draw(
                        Canvas,
                        Ink.Shorten(Value, Weight, Size, Room - PAD),
                        Column == 0 ? X : X + Room,
                        IsHead ? Top + COLUMN_BASE : RowTop + ROW_BASE,
                        Weight,
                        Size,
                        Color,
                        Column == 0 ? SKTextAlign.Left : SKTextAlign.Right);
                    X += Room;
                }

                if (Row >= 0)
                    Canvas.DrawLine(Left, RowTop + ROW_HEIGHT, Left + Width, RowTop + ROW_HEIGHT, Light);
            }
        }
    }
}
