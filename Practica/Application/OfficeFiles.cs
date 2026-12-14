using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace Practica
{
    public sealed class XlsxCell
    {
        public XlsxCell(object value, int style) { Value = value; Style = style; }
        public object Value { get; }
        public int Style { get; }
    }

    public sealed class WordBlock
    {
        public string Text { get; set; }
        public bool Bold { get; set; }
        public bool Muted { get; set; }
        public bool Center { get; set; }
        public int Size { get; set; } = 22;
        public string[][] Table { get; set; }
    }

    public static class OfficeFiles
    {
        public const int StyleHeader = 1, StyleText = 2, StyleMoney = 3, StyleDate = 4, StyleGood = 5, StyleWarn = 6,
            StyleBad = 7, StyleTotal = 8, StyleTotalText = 9, StyleTitle = 10;

        private const string Declaration = "<?xml version='1.0' encoding='UTF-8' standalone='yes'?>";
        private static readonly DateTime ExcelEpoch = new DateTime(1899, 12, 30);

        public static void SaveExcel(string path, string sheetName, IList<XlsxCell[]> rows, IList<int> widths)
        {
            var sheet = new StringBuilder();
            sheet.Append(Declaration);
            sheet.Append(@"<worksheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>");
            sheet.Append(@"<sheetViews><sheetView workbookViewId='0'><pane ySplit='1' topLeftCell='A2' activePane='bottomLeft' state='frozen'/></sheetView></sheetViews>");
            sheet.Append(@"<sheetFormatPr defaultRowHeight='15'/>");
            if (widths.Count > 0)
            {
                sheet.Append("<cols>");
                for (int i = 0; i < widths.Count; i++)
                    sheet.Append("<col min='" + (i + 1) + "' max='" + (i + 1) + "' width='" + widths[i].ToString(CultureInfo.InvariantCulture) + "' customWidth='1'/>");
                sheet.Append("</cols>");
            }
            sheet.Append("<sheetData>");
            for (int r = 0; r < rows.Count; r++)
            {
                sheet.Append("<row r='" + (r + 1) + "'>");
                for (int c = 0; c < rows[r].Length; c++) sheet.Append(CellXml(ColumnName(c) + (r + 1), rows[r][c]));
                sheet.Append("</row>");
            }
            sheet.Append("</sheetData>");
            sheet.Append(@"<pageMargins left='0.5' right='0.5' top='0.75' bottom='0.75' header='0.3' footer='0.3'/>");
            sheet.Append(@"<pageSetup paperSize='9' orientation='landscape'/>");
            sheet.Append("</worksheet>");

            string workbook = Declaration +
                @"<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>" +
                "<sheets><sheet name='" + Escape(SheetName(sheetName)) + "' sheetId='1' r:id='rId1'/></sheets></workbook>";
            WriteZip(path, new[]
            {
                new KeyValuePair<string, string>("[Content_Types].xml", Declaration +
                    @"<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>" +
                    @"<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>" +
                    @"<Default Extension='xml' ContentType='application/xml'/>" +
                    @"<Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/>" +
                    @"<Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/>" +
                    @"<Override PartName='/xl/styles.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml'/>" +
                    "</Types>"),
                new KeyValuePair<string, string>("_rels/.rels", Declaration +
                    @"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>" +
                    @"<Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='xl/workbook.xml'/>" +
                    "</Relationships>"),
                new KeyValuePair<string, string>("xl/workbook.xml", workbook),
                new KeyValuePair<string, string>("xl/_rels/workbook.xml.rels", Declaration +
                    @"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>" +
                    @"<Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet' Target='worksheets/sheet1.xml'/>" +
                    @"<Relationship Id='rId2' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles' Target='styles.xml'/>" +
                    "</Relationships>"),
                new KeyValuePair<string, string>("xl/styles.xml", Styles()),
                new KeyValuePair<string, string>("xl/worksheets/sheet1.xml", sheet.ToString())
            });
        }

        public static void SaveWord(string path, bool landscape, IList<WordBlock> blocks)
        {
            var body = new StringBuilder();
            foreach (var block in blocks)
            {
                if (block.Table != null)
                {
                    body.Append(TableXml(block.Table, landscape));
                    body.Append(Paragraph("", false, false, 22, false));
                    continue;
                }
                foreach (string line in (block.Text ?? "").Split('\n'))
                    body.Append(Paragraph(line.TrimEnd('\r'), block.Bold, block.Muted, block.Size, block.Center));
            }
            int width = landscape ? 16838 : 11906, height = landscape ? 11906 : 16838;
            string section = "<w:sectPr><w:pgSz w:w='" + width + "' w:h='" + height + "'" + (landscape ? " w:orient='landscape'" : "") +
                "/><w:pgMar w:top='1134' w:right='1134' w:bottom='1134' w:left='1134' w:header='567' w:footer='567' w:gutter='0'/></w:sectPr>";
            string document = Declaration +
                "<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:body>" +
                body.ToString() + section + "</w:body></w:document>";
            WriteZip(path, new[]
            {
                new KeyValuePair<string, string>("[Content_Types].xml", Declaration +
                    @"<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>" +
                    @"<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>" +
                    @"<Default Extension='xml' ContentType='application/xml'/>" +
                    @"<Override PartName='/word/document.xml' ContentType='application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml'/>" +
                    "</Types>"),
                new KeyValuePair<string, string>("_rels/.rels", Declaration +
                    @"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>" +
                    @"<Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='word/document.xml'/>" +
                    "</Relationships>"),
                new KeyValuePair<string, string>("word/document.xml", document)
            });
        }

        public static string ColumnName(int index)
        {
            string name = "";
            index++;
            while (index > 0)
            {
                int remainder = (index - 1) % 26;
                name = (char)('A' + remainder) + name;
                index = (index - 1) / 26;
            }
            return name;
        }

        public static string Escape(string text) =>
            SecurityElement.Escape(new string((text ?? "").Where(IsXmlChar).ToArray()));

        private static bool IsXmlChar(char c) =>
            c == 9 || c == 10 || c == 13 || (c >= 0x20 && c <= 0xD7FF) || (c >= 0xE000 && c <= 0xFFFD);

        private static string SheetName(string name)
        {
            var clean = new string((name ?? "Лист").Where(c => "[]:*?/\\".IndexOf(c) < 0).ToArray());
            return clean.Length == 0 ? "Лист" : clean.Substring(0, Math.Min(31, clean.Length));
        }

        private static string CellXml(string reference, XlsxCell cell)
        {
            object value = cell.Value;
            string attributes = " r='" + reference + "' s='" + cell.Style + "'";
            if (value == null || value == DBNull.Value) return "<c" + attributes + "/>";
            if (value is DateTime)
                return "<c" + attributes + "><v>" + (((DateTime)value).Date - ExcelEpoch).TotalDays.ToString("R", CultureInfo.InvariantCulture) + "</v></c>";
            if (value is decimal || value is double || value is float || value is int || value is long)
                return "<c" + attributes + "><v>" + Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture) + "</v></c>";
            return "<c" + attributes + " t='inlineStr'><is><t xml:space='preserve'>" +
                Escape(Convert.ToString(value, CultureInfo.InvariantCulture)) + "</t></is></c>";
        }

        private static string Paragraph(string text, bool bold, bool muted, int size, bool center)
        {
            string properties = "<w:pPr><w:spacing w:before='0' w:after='100'/>" + (center ? "<w:jc w:val='center'/>" : "") + "</w:pPr>";
            if (text.Length == 0) return "<w:p>" + properties + "</w:p>";
            string run = "<w:r><w:rPr>" + (bold ? "<w:b/>" : "") + (muted ? "<w:color w:val='46586C'/>" : "") +
                "<w:sz w:val='" + size + "'/><w:szCs w:val='" + size + "'/></w:rPr><w:t xml:space='preserve'>" + Escape(text) + "</w:t></w:r>";
            return "<w:p>" + properties + run + "</w:p>";
        }

        private static string TableXml(string[][] table, bool landscape)
        {
            int columns = table.Max(r => r.Length);
            int total = landscape ? 14570 : 9638;
            var weights = new double[columns];
            for (int c = 0; c < columns; c++)
            {
                double longest = table.Select(r => c < r.Length ? (r[c] ?? "").Length : 0).Average();
                double header = c < table[0].Length ? Math.Min(40, (table[0][c] ?? "").Length) : 0;
                weights[c] = Math.Max(6, Math.Max(longest, header));
            }
            double sum = weights.Sum();
            var widths = weights.Select(w => (int)Math.Round(total * w / sum)).ToArray();
            var sb = new StringBuilder();
            sb.Append("<w:tbl><w:tblPr><w:tblW w:w='" + total + "' w:type='dxa'/><w:tblBorders>");
            foreach (string edge in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
                sb.Append("<w:" + edge + " w:val='single' w:sz='4' w:space='0' w:color='8FA9C4'/>");
            sb.Append("</w:tblBorders><w:tblLayout w:type='fixed'/></w:tblPr><w:tblGrid>");
            foreach (int width in widths) sb.Append("<w:gridCol w:w='" + width + "'/>");
            sb.Append("</w:tblGrid>");
            for (int r = 0; r < table.Length; r++)
            {
                bool header = r == 0;
                sb.Append("<w:tr>");
                if (header) sb.Append("<w:trPr><w:tblHeader/></w:trPr>");
                for (int c = 0; c < columns; c++)
                {
                    string text = c < table[r].Length ? table[r][c] ?? "" : "";
                    sb.Append("<w:tc><w:tcPr><w:tcW w:w='" + widths[c] + "' w:type='dxa'/>" +
                        (header ? "<w:shd w:val='clear' w:color='auto' w:fill='99B4D1'/>" : "") + "</w:tcPr>" +
                        Paragraph(text, header, false, 18, false) + "</w:tc>");
                }
                sb.Append("</w:tr>");
            }
            sb.Append("</w:tbl>");
            return sb.ToString();
        }

        private static string Styles() => @"<?xml version='1.0' encoding='UTF-8' standalone='yes'?>
<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'>
<numFmts count='2'><numFmt numFmtId='164' formatCode='dd\.mm\.yyyy'/><numFmt numFmtId='165' formatCode='#,##0.00'/></numFmts>
<fonts count='4'>
<font><sz val='11'/><name val='Calibri'/><family val='2'/></font>
<font><b/><sz val='11'/><name val='Calibri'/><family val='2'/></font>
<font><b/><sz val='14'/><color rgb='FF1E1E1E'/><name val='Calibri'/><family val='2'/></font>
<font><b/><sz val='11'/><color rgb='FF8E1B1F'/><name val='Calibri'/><family val='2'/></font>
</fonts>
<fills count='7'>
<fill><patternFill patternType='none'/></fill>
<fill><patternFill patternType='gray125'/></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FF99B4D1'/><bgColor indexed='64'/></patternFill></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FFDAF0DE'/><bgColor indexed='64'/></patternFill></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FFFFF0C4'/><bgColor indexed='64'/></patternFill></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FFF6D6D6'/><bgColor indexed='64'/></patternFill></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FFDCE8F3'/><bgColor indexed='64'/></patternFill></fill>
</fills>
<borders count='2'>
<border><left/><right/><top/><bottom/><diagonal/></border>
<border><left style='thin'><color rgb='FFB5C7D8'/></left><right style='thin'><color rgb='FFB5C7D8'/></right><top style='thin'><color rgb='FFB5C7D8'/></top><bottom style='thin'><color rgb='FFB5C7D8'/></bottom><diagonal/></border>
</borders>
<cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>
<cellXfs count='11'>
<xf numFmtId='0' fontId='0' fillId='0' borderId='0' xfId='0'/>
<xf numFmtId='0' fontId='1' fillId='2' borderId='1' xfId='0' applyFont='1' applyFill='1' applyBorder='1' applyAlignment='1'><alignment vertical='center' wrapText='1'/></xf>
<xf numFmtId='0' fontId='0' fillId='0' borderId='1' xfId='0' applyBorder='1'/>
<xf numFmtId='165' fontId='0' fillId='0' borderId='1' xfId='0' applyNumberFormat='1' applyBorder='1'/>
<xf numFmtId='164' fontId='0' fillId='0' borderId='1' xfId='0' applyNumberFormat='1' applyBorder='1'/>
<xf numFmtId='0' fontId='0' fillId='3' borderId='1' xfId='0' applyFill='1' applyBorder='1'/>
<xf numFmtId='0' fontId='0' fillId='4' borderId='1' xfId='0' applyFill='1' applyBorder='1'/>
<xf numFmtId='0' fontId='0' fillId='5' borderId='1' xfId='0' applyFill='1' applyBorder='1'/>
<xf numFmtId='165' fontId='1' fillId='6' borderId='1' xfId='0' applyNumberFormat='1' applyFont='1' applyFill='1' applyBorder='1'/>
<xf numFmtId='0' fontId='1' fillId='6' borderId='1' xfId='0' applyFont='1' applyFill='1' applyBorder='1'/>
<xf numFmtId='0' fontId='2' fillId='0' borderId='0' xfId='0' applyFont='1'/>
</cellXfs>
<cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles>
</styleSheet>";

        private static void WriteZip(string path, KeyValuePair<string, string>[] parts)
        {
            if (File.Exists(path)) File.Delete(path);
            using (var stream = File.Create(path))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                foreach (var part in parts)
                {
                    var entry = zip.CreateEntry(part.Key, CompressionLevel.Optimal);
                    using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                        writer.Write(part.Value);
                }
        }
    }
}
