using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ResursKapacitet.Api.Services.Xlsx;

/// <summary>Cellstilarna i XlsxWriter. Nivåerna 0–5 är en ljus skala i accentfärgen.</summary>
public enum XStyle
{
    Default, Title, Muted, Header, Text, Wrap, Number, Date, Bold, Group, Footnote,
    Level0, Level1, Level2, Level3, Level4, Level5,
    Level0Bold, Level1Bold, Level2Bold, Level3Bold, Level4Bold, Level5Bold,
    PriorityHog, PriorityMedel, PriorityLag, PriorityIngen,
}

/// <summary>En cell: text, tal eller datum med en stil.</summary>
public readonly record struct XCell(object? Value, XStyle Style = XStyle.Text)
{
    public static implicit operator XCell(string? text) => new(text);
}

/// <summary>
/// En liten hjälpklass för riktiga Excel-filer (.xlsx) med Open XML SDK: flikar, stilar, kolumnbredder, sammanslagna
/// celler, låsta rubriker, filter och utskriftsinställningar. Används av kompetensplanen och senare av matrisen och
/// medarbetarsamtalet, så att alla exporter ser likadana ut. Färgerna är desamma som i tokens.css (ljust tema).
/// </summary>
public sealed class XlsxWriter
{
    // Från tokens.css: --accent, --accent-soft, --surface-2, --text-muted och linjefärgen.
    private const string Accent = "2457D6";
    private const string AccentSoft = "E6EDFC";
    private const string Surface2 = "F0F2F5";
    private const string Muted = "5B6472";
    private const string Line = "D5DAE1";
    // Nivå 0–5: vit till en mellanblå accentton. Mörk text syns på alla.
    private static readonly string[] LevelFills = ["FFFFFF", "EEF3FD", "DCE6FB", "C2D3F7", "A3BCF2", "7E9FEA"];
    // Prioritet: en grå-blå skala, inte rött och grönt.
    private static readonly string[] PriorityFills = ["A3BCF2", "C2D3F7", "E6EDFC", Surface2];

    private readonly List<XSheet> _sheets = [];

    public XSheet AddSheet(string name)
    {
        var sheet = new XSheet(SheetName(name, _sheets.Select(s => s.Name)));
        _sheets.Add(sheet);
        return sheet;
    }

    /// <summary>Fliknamn: högst 31 tecken och utan tecknen [ ] : * ? / \.</summary>
    private static string SheetName(string name, IEnumerable<string> taken)
    {
        var clean = new string(name.Where(c => !"[]:*?/\\".Contains(c)).ToArray()).Trim('\'').Trim();
        if (clean.Length == 0) clean = "Blad";
        if (clean.Length > 31) clean = clean[..31];
        var result = clean;
        for (var i = 2; taken.Contains(result, StringComparer.OrdinalIgnoreCase); i++)
            result = $"{clean[..Math.Min(clean.Length, 27)]} ({i})";
        return result;
    }

    /// <summary>Tar bort tecken som inte får finnas i XML (styrtecken utom tab och radbrytning).</summary>
    public static string CleanText(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Replace("\r\n", "\n"))
            if (c is '\t' or '\n' || (c >= 0x20 && c != 0xFFFE && c != 0xFFFF))
                sb.Append(c);
        // Excel tillåter högst 32 767 tecken i en cell.
        return sb.Length > 32_000 ? sb.ToString(0, 32_000) + "…" : sb.ToString();
    }

    public byte[] Save()
    {
        using var ms = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(ms, SpreadsheetDocumentType.Workbook))
        {
            var wb = doc.AddWorkbookPart();
            wb.Workbook = new Workbook();
            var styles = wb.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = Stylesheet();
            var sheets = new Sheets();
            var names = new DefinedNames();
            for (var i = 0; i < _sheets.Count; i++)
            {
                var s = _sheets[i];
                var part = wb.AddNewPart<WorksheetPart>();
                part.Worksheet = s.Build();
                sheets.Append(new Sheet { Id = wb.GetIdOfPart(part), SheetId = (uint)(i + 1), Name = s.Name });
                if (s.PrintTitleRow is { } row)
                    names.Append(new DefinedName($"'{s.Name.Replace("'", "''")}'!${row}:${row}")
                        { Name = "_xlnm.Print_Titles", LocalSheetId = (uint)i });
            }
            wb.Workbook.Append(sheets);
            if (names.HasChildren) wb.Workbook.Append(names);
            wb.Workbook.Save();
        }
        return ms.ToArray();
    }

    private static Stylesheet Stylesheet()
    {
        // Typsnitt: 0 vanlig, 1 fet, 2 fet vit, 3 rubrik, 4 grå, 5 liten grå
        var fonts = new Fonts(
            Font(),
            Font(bold: true),
            Font(bold: true, color: "FFFFFF"),
            Font(bold: true, size: 15),
            Font(color: Muted),
            Font(color: Muted, size: 9));
        // Fyllningar: 0 och 1 krävs, 2 accent, 3 yta, 4 accent-soft, 5–10 nivåer, 11–14 prioritet
        var fills = new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
            new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
            Solid(Accent), Solid(Surface2), Solid(AccentSoft));
        foreach (var f in LevelFills) fills.Append(Solid(f));
        foreach (var f in PriorityFills) fills.Append(Solid(f));
        // Ramar: 0 ingen, 1 tunn linje runt om
        var borders = new Borders(new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder()),
            new Border(Side<LeftBorder>(), Side<RightBorder>(), Side<TopBorder>(), Side<BottomBorder>(), new DiagonalBorder()));
        var numberingFormats = new NumberingFormats(new NumberingFormat { NumberFormatId = 164, FormatCode = "yyyy-mm-dd" });

        CellFormat Format(uint font = 0, uint fill = 0, uint border = 0, uint numFmt = 0, bool wrap = false,
            HorizontalAlignmentValues? h = null, VerticalAlignmentValues? v = null)
        {
            var cf = new CellFormat
            {
                FontId = font, FillId = fill, BorderId = border, NumberFormatId = numFmt,
                ApplyFont = font != 0, ApplyFill = fill != 0, ApplyBorder = border != 0, ApplyNumberFormat = numFmt != 0,
            };
            if (wrap || h is not null || v is not null)
            {
                cf.ApplyAlignment = true;
                cf.Alignment = new Alignment { WrapText = wrap ? true : null, Horizontal = h, Vertical = v ?? VerticalAlignmentValues.Top };
            }
            return cf;
        }

        var top = VerticalAlignmentValues.Top;
        var center = HorizontalAlignmentValues.Center;
        var formats = new Dictionary<XStyle, CellFormat>
        {
            [XStyle.Default] = Format(),
            [XStyle.Title] = Format(font: 3),
            [XStyle.Muted] = Format(font: 4),
            [XStyle.Header] = Format(font: 2, fill: 2, border: 1, wrap: true, v: VerticalAlignmentValues.Center),
            [XStyle.Text] = Format(border: 1, v: top),
            [XStyle.Wrap] = Format(border: 1, wrap: true, v: top),
            [XStyle.Number] = Format(border: 1, h: center, v: top),
            [XStyle.Date] = Format(border: 1, numFmt: 164, h: center, v: top),
            [XStyle.Bold] = Format(font: 1),
            [XStyle.Group] = Format(font: 1, fill: 3, border: 1, wrap: true, v: top),
            [XStyle.Footnote] = Format(font: 5),
        };
        for (var i = 0; i <= 5; i++)
        {
            formats[XStyle.Level0 + i] = Format(fill: (uint)(5 + i), border: 1, h: center, v: top);
            formats[XStyle.Level0Bold + i] = Format(font: 1, fill: (uint)(5 + i), border: 1, h: center, v: top);
        }
        for (var i = 0; i < 4; i++) formats[XStyle.PriorityHog + i] = Format(fill: (uint)(11 + i), border: 1, v: top);

        var cellFormats = new CellFormats();
        foreach (XStyle s in Enum.GetValues<XStyle>()) cellFormats.Append(formats[s]);

        return new Stylesheet(numberingFormats, fonts, fills, borders,
            new CellStyleFormats(new CellFormat { FontId = 0, FillId = 0, BorderId = 0, NumberFormatId = 0 }),
            cellFormats,
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }));
    }

    private static Font Font(bool bold = false, string? color = null, double size = 11)
    {
        var f = new Font();
        if (bold) f.Append(new Bold());
        f.Append(new FontSize { Val = size });
        if (color is not null) f.Append(new Color { Rgb = "FF" + color });
        f.Append(new FontName { Val = "Calibri" });
        f.Append(new FontFamilyNumbering { Val = 2 });
        return f;
    }

    private static Fill Solid(string rgb) => new(new PatternFill(
        new ForegroundColor { Rgb = "FF" + rgb }, new BackgroundColor { Indexed = 64 }) { PatternType = PatternValues.Solid });

    private static T Side<T>() where T : BorderPropertiesType, new() =>
        new() { Style = BorderStyleValues.Thin, Color = new Color { Rgb = "FF" + Line } };
}

/// <summary>En flik i XlsxWriter.</summary>
public sealed class XSheet(string name)
{
    public string Name { get; } = name;
    public int? PrintTitleRow { get; private set; }

    private readonly SortedDictionary<int, SortedDictionary<int, XCell>> _rows = [];
    private readonly Dictionary<int, double> _heights = [];
    private readonly List<string> _merges = [];
    private double[] _widths = [];
    private (int Row, int Col)? _freeze;
    private string? _filter;
    private bool _landscape;
    private string? _footer;

    /// <summary>Kolumnbredder i tecken, från kolumn A.</summary>
    public XSheet Columns(params double[] widths) { _widths = widths; return this; }

    /// <summary>Skriver en rad från kolumn A (rad räknas från 1).</summary>
    public XSheet Row(int row, params XCell[] cells)
    {
        for (var i = 0; i < cells.Length; i++) Set(row, i + 1, cells[i]);
        return this;
    }

    public XSheet Set(int row, int col, XCell cell)
    {
        if (!_rows.TryGetValue(row, out var r)) _rows[row] = r = [];
        r[col] = cell;
        return this;
    }

    public XSheet Height(int row, double height) { _heights[row] = height; return this; }

    /// <summary>Slår ihop celler, t.ex. (6, 1, 9, 1) för A6:A9.</summary>
    public XSheet Merge(int fromRow, int fromCol, int toRow, int toCol)
    {
        if (fromRow != toRow || fromCol != toCol) _merges.Add($"{Ref(fromRow, fromCol)}:{Ref(toRow, toCol)}");
        return this;
    }

    /// <summary>Låser raderna ovanför och kolumnerna till vänster om cellen.</summary>
    public XSheet Freeze(int rows, int cols) { _freeze = (rows, cols); return this; }

    public XSheet Filter(int fromRow, int fromCol, int toRow, int toCol)
    {
        _filter = $"{Ref(fromRow, fromCol)}:{Ref(toRow, toCol)}";
        return this;
    }

    /// <summary>Utskrift på A4, en sida bred. Rubrikraden upprepas och sidfoten får en text och sidnummer.</summary>
    public XSheet Print(bool landscape, int? titleRow = null, string? footer = null)
    {
        _landscape = landscape;
        PrintTitleRow = titleRow;
        _footer = footer;
        return this;
    }

    public static string Column(int col)
    {
        var s = "";
        for (; col > 0; col = (col - 1) / 26) s = (char)('A' + (col - 1) % 26) + s;
        return s;
    }

    public static string Ref(int row, int col) => $"{Column(col)}{row}";

    internal Worksheet Build()
    {
        var ws = new Worksheet();
        ws.Append(new SheetProperties(new PageSetupProperties { FitToPage = true }));
        var view = new SheetView { WorkbookViewId = 0 };
        if (_freeze is { } f && (f.Row > 0 || f.Col > 0))
        {
            var topLeft = Ref(f.Row + 1, f.Col + 1);
            var pane = f.Row > 0 && f.Col > 0 ? PaneValues.BottomRight : f.Row > 0 ? PaneValues.BottomLeft : PaneValues.TopRight;
            view.Append(new Pane
            {
                HorizontalSplit = f.Col > 0 ? f.Col : null, VerticalSplit = f.Row > 0 ? f.Row : null, TopLeftCell = topLeft,
                ActivePane = pane, State = PaneStateValues.Frozen,
            });
            view.Append(new Selection { Pane = pane, ActiveCell = topLeft, SequenceOfReferences = new ListValue<StringValue> { InnerText = topLeft } });
        }
        ws.Append(new SheetViews(view));
        ws.Append(new SheetFormatProperties { DefaultRowHeight = 15 });
        if (_widths.Length > 0)
        {
            var cols = new Columns();
            for (var i = 0; i < _widths.Length; i++)
                cols.Append(new Column { Min = (uint)(i + 1), Max = (uint)(i + 1), Width = _widths[i], CustomWidth = true });
            ws.Append(cols);
        }

        var data = new SheetData();
        foreach (var (rowIndex, cells) in _rows)
        {
            var row = new Row { RowIndex = (uint)rowIndex };
            if (_heights.TryGetValue(rowIndex, out var h)) { row.Height = h; row.CustomHeight = true; }
            foreach (var (col, cell) in cells) row.Append(Cell(Ref(rowIndex, col), cell));
            data.Append(row);
        }
        ws.Append(data);
        if (_filter is not null) ws.Append(new AutoFilter { Reference = _filter });
        if (_merges.Count > 0)
            ws.Append(new MergeCells(_merges.Select(m => new MergeCell { Reference = m })) { Count = (uint)_merges.Count });
        ws.Append(new PageMargins { Left = 0.5, Right = 0.5, Top = 0.6, Bottom = 0.7, Header = 0.3, Footer = 0.3 });
        ws.Append(new PageSetup
        {
            PaperSize = 9, Orientation = _landscape ? OrientationValues.Landscape : OrientationValues.Portrait,
            FitToWidth = 1, FitToHeight = 0,
        });
        if (_footer is not null)
            ws.Append(new HeaderFooter(new OddFooter($"&L{EscapeFooter(_footer)}&RSida &P av &N")));
        return ws;
    }

    private static string EscapeFooter(string s) => XlsxWriter.CleanText(s).Replace("&", "&&").Replace("\n", " ");

    private static Cell Cell(string reference, XCell cell)
    {
        var c = new Cell { CellReference = reference, StyleIndex = (uint)cell.Style };
        switch (cell.Value)
        {
            case null:
                break;
            case int or long or double or decimal:
                c.CellValue = new CellValue(Convert.ToDouble(cell.Value));
                c.DataType = CellValues.Number;
                break;
            case DateOnly d:
                c.CellValue = new CellValue(d.ToDateTime(TimeOnly.MinValue).ToOADate());
                break;
            case DateTime dt:
                c.CellValue = new CellValue(dt.Date.ToOADate());
                break;
            default:
                var text = XlsxWriter.CleanText(cell.Value.ToString() ?? "");
                c.DataType = CellValues.InlineString;
                c.InlineString = new InlineString(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
                break;
        }
        return c;
    }
}
