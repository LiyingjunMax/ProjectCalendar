using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ProjectCalendar
{
    // A local, text-only list keeps Excel/WPS independent of the team workbook's path.
    internal static class PersonalVersionList
    {
        private const string ListSheet = "日历版本列表", RangeName = "ProjectCalendarVersions";
        private const string PersonalSheet = "其他节点";

        internal static bool Update(string path, IEnumerable<string> versions)
        {
            path = Path.GetFullPath(path);
            if (!string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal))
                throw new InvalidDataException("请选择个人节点工作簿。");
            var names = versions.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (names.Length > 1048576 || names.Any(v => v.Length > 32767))
                throw new InvalidDataException("版本列表超出 Excel 容量。");

            var owner = Path.Combine(Path.GetDirectoryName(path), "~$" + Path.GetFileName(path));
            if (File.Exists(owner)) throw new IOException("个人节点表正在编辑。");
            var original = File.ReadAllBytes(path);

            using (var copy = new MemoryStream())
            {
                copy.Write(original, 0, original.Length);
                copy.Position = 0;
                using (var doc = SpreadsheetDocument.Open(copy, true, new OpenSettings { AutoSave = false }))
                {
                    if (!UpdateWorkbook(doc.WorkbookPart, names)) return false;
                    if (doc.WorkbookPart.Workbook.WorkbookProtection?.LockStructure?.Value == true)
                        throw new InvalidDataException("个人节点表的工作簿结构已受保护。");
                }
                if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    throw new UnauthorizedAccessException("个人节点表为只读文件。");

                // Commit only a complete file. Hold off writers while checking the source
                // again and replacing it atomically on the same volume.
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var output = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        copy.WriteTo(output);
                        output.Flush(true);
                    }
                    using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    using (var reader = new BinaryReader(file))
                    {
                        if (File.Exists(owner) || file.Length != original.Length ||
                            !reader.ReadBytes(original.Length).SequenceEqual(original))
                            throw new IOException("个人节点表刚刚发生了变化，稍后重试。");
                        File.Replace(temp, path, null);
                    }
                    return true;
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }

        private static bool UpdateWorkbook(WorkbookPart part, string[] names)
        {
            var book = part?.Workbook;
            var sheets = book?.Sheets?.Elements<Sheet>().ToList();
            if (sheets == null || sheets.Count(s => s.Name?.Value?.Trim() == PersonalSheet) != 1 ||
                sheets.Any(s => new[] { "版本排期", "休假调班", "自定义节点" }.Contains(s.Name?.Value?.Trim())))
                throw new InvalidDataException("只能为个人节点表同步版本。");
            var personal = sheets.Single(s => s.Name?.Value?.Trim() == PersonalSheet);
            Worksheet SheetContent(Sheet s) => (part.GetPartById(s.Id.Value) as WorksheetPart)?.Worksheet
                ?? throw new InvalidDataException("个人节点表工作表无效。");
            var input = SheetContent(personal);
            var shared = part.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>()
                .Select(s => s.InnerText).ToArray() ?? Array.Empty<string>();
            string Value(Cell c) => c.DataType?.Value == CellValues.SharedString
                ? shared[int.Parse(c.CellValue.Text, CultureInfo.InvariantCulture)] : c.InnerText;
            var rows = input.GetFirstChild<SheetData>()?.Elements<Row>().ToList();
            var headers = rows?.FirstOrDefault(r => r.RowIndex?.Value == 5)?.Elements<Cell>().ToList();
            if (headers == null || new[] { "日期", "节点名称", "所属版本", "备注" }
                .Any(title => headers.Count(c => Value(c).Trim() == title) != 1))
                throw new InvalidDataException("请检查个人节点表第 5 行表头。");
            var address = headers.Single(c => Value(c).Trim() == "所属版本").CellReference?.Value ?? "";
            if (!Regex.IsMatch(address, "^[A-Z]{1,3}5$")) throw new InvalidDataException("无法定位所属版本列。");
            var column = address.Substring(0, address.Length - 1);
            uint last = Math.Max(1005u, rows.Max(r => r.RowIndex?.Value ?? 0u));

            var list = sheets.SingleOrDefault(s => s.Name?.Value == ListSheet);
            var definition = book.DefinedNames?.Elements<DefinedName>().SingleOrDefault(n =>
                string.Equals(n.Name, RangeName, StringComparison.OrdinalIgnoreCase));
            // Never take ownership of an unrelated user-defined sheet or named range.
            if ((list == null) != (definition == null) || (list != null &&
                ((list.State?.Value ?? SheetStateValues.Visible) == SheetStateValues.Visible ||
                 definition.LocalSheetId != null || !Regex.IsMatch(definition.Text ?? "",
                    @"^=?'?" + ListSheet + @"'?!\$?A\$?1(:\$?A\$?[0-9]+)?$"))))
                throw new InvalidDataException("版本列表工作表或命名区域已被占用。");

            bool changed = false;
            if (list == null)
            {
                var listPart = part.AddNewPart<WorksheetPart>();
                listPart.Worksheet = new Worksheet(new SheetData());
                list = book.Sheets.AppendChild(new Sheet {
                    SheetId = checked(sheets.Max(s => s.SheetId.Value) + 1u),
                    Id = part.GetIdOfPart(listPart), Name = ListSheet, State = SheetStateValues.Hidden
                });
                if (book.DefinedNames == null) book.DefinedNames = new DefinedNames();
                definition = book.DefinedNames.AppendChild(new DefinedName { Name = RangeName });
                changed = true;
            }

            string formula = "'" + ListSheet + "'!$A$1:$A$" + Math.Max(1, names.Length);
            string previous = (definition.Text ?? "").Replace("'", "").TrimStart('=');
            bool resize = previous != formula.Replace("'", "") && !(names.Length <= 1 && previous == ListSheet + "!$A$1");
            var cache = SheetContent(list);
            var data = cache.GetFirstChild<SheetData>();
            var current = data?.Elements<Row>().SelectMany(r => r.Elements<Cell>()).ToArray();
            if (current == null || current.Any(c => c.CellFormula != null ||
                !Regex.IsMatch(c.CellReference?.Value ?? "", "^A[0-9]+$")))
                throw new InvalidDataException("版本列表工作表包含其他数据。");
            if (changed || current.Length != names.Length ||
                current.Where((c, i) => c.CellReference != "A" + (i + 1) || Value(c) != names[i]).Any())
            {
                if (cache.GetFirstChild<SheetProtection>()?.Sheet?.Value == true)
                    throw new InvalidDataException("版本列表工作表已受保护。");
                uint? style = current.FirstOrDefault()?.StyleIndex?.Value;
                data.RemoveAllChildren<Row>();
                for (int i = 0; i < names.Length; ++i)
                {
                    var cell = new Cell(new InlineString(new Text(names[i]))) {
                        CellReference = "A" + (i + 1), DataType = CellValues.InlineString
                    };
                    if (style.HasValue) cell.StyleIndex = style.Value;
                    data.AppendChild(new Row(cell) { RowIndex = (uint)i + 1 });
                }
                if (cache.SheetDimension != null) cache.SheetDimension.Reference = "A1:A" + Math.Max(1, names.Length);
                cache.Save();
                changed = true;
            }
            if (resize) { definition.Text = formula; book.Save(); changed = true; }
            if (UpdateRule(input, column, last)) { input.Save(); changed = true; }
            return changed;
        }

        private static bool UpdateRule(Worksheet sheet, string column, uint last)
        {
            var rules = sheet.GetFirstChild<DataValidations>();
            if (rules == null)
            {
                rules = new DataValidations();
                sheet.AddChild(rules);
            }
            string expected = column + "6:" + column + last;
            var owned = rules.Elements<DataValidation>().Where(v =>
                string.Equals(v.Formula1?.Text?.TrimStart('='), RangeName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (owned.Count == 1)
            {
                var r = owned[0];
                if (r.Type?.Value == DataValidationValues.List && r.AllowBlank?.Value == true &&
                    r.ShowDropDown?.Value != true && r.SequenceOfReferences?.InnerText?.Replace("$", "") == expected)
                    return false;
            }
            if (sheet.GetFirstChild<SheetProtection>()?.Sheet?.Value == true)
                throw new InvalidDataException("个人节点工作表已受保护。");
            foreach (var r in owned) r.Remove();
            // Overlapping validation ranges can force Excel to repair the worksheet.
            foreach (var rule in rules.Elements<DataValidation>())
            {
                var references = rule.SequenceOfReferences?.InnerText ?? "";
                foreach (var range in references.Replace("$", "").Split(' '))
                {
                    var match = Regex.Match(range, @"^([A-Z]+)([0-9]+)(?::([A-Z]+)([0-9]+))?$");
                    if (!match.Success) continue;
                    var firstColumn = match.Groups[1].Value;
                    var endColumn = match.Groups[3].Success ? match.Groups[3].Value : firstColumn;
                    var firstRow = uint.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                    var endRow = match.Groups[4].Success ? uint.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture) : firstRow;
                    bool Before(string a, string b) => a.Length != b.Length ? a.Length < b.Length : string.CompareOrdinal(a, b) < 0;
                    if (!Before(column, firstColumn) && !Before(endColumn, column) && firstRow <= last && endRow >= 6)
                        throw new InvalidDataException("所属版本列已有其他数据验证，未覆盖原有设置。");
                }
            }
            rules.AppendChild(new DataValidation(new Formula1(RangeName)) {
                Type = DataValidationValues.List, AllowBlank = true,
                SequenceOfReferences = new ListValue<StringValue> { InnerText = expected }
            });
            rules.Count = (uint)rules.Elements<DataValidation>().Count();
            return true;
        }
    }
}
