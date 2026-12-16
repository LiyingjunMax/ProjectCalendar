using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using ProjectCalendar.Core;

namespace ProjectCalendar.Tests
{
    internal static class PersonalVersionListTests
    {
        private static void Check(bool ok, string scenario)
        {
            if (!ok) throw new InvalidOperationException("Version dropdown: " + scenario);
        }

        internal static void Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "calendar-list-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "personal.xlsx");
            string owner = Path.Combine(folder, "~$personal.xlsx");
            try
            {
                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "个人节点.xlsx"), path);
                string[] names = { "2.20", "联调,版本", "=1+2", new string('x', 260) };
                // The bundled template works before first launch. A no-op must not
                // even touch the timestamp because both files have active watchers.
                Verify(path, "D6:D1005", "示例 1.0");
                Unchanged(path, () => Check(!PersonalVersionList.Update(path, new[] { "示例 1.0" }), "template"));
                Check(PersonalVersionList.Update(path, names), "new list");
                Verify(path, "D6:D1005", names);
                Unchanged(path, () => Check(!PersonalVersionList.Update(path, names), "idempotent"));
                File.WriteAllText(owner, "WPS");
                Unchanged(path, () => Refused<IOException>(path));
                File.Delete(owner);
                Unchanged(path, () => {
                    using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        Refused<IOException>(path);
                });
                var attributes = File.GetAttributes(path);
                File.SetAttributes(path, attributes | FileAttributes.ReadOnly);
                try { Unchanged(path, () => Refused<UnauthorizedAccessException>(path)); }
                finally { File.SetAttributes(path, attributes); }
                Check(PersonalVersionList.Update(path, Array.Empty<string>()), "retry after unlock");
                Verify(path, "D6:D1005");
                Unchanged(path, () => Check(!PersonalVersionList.Update(path, Array.Empty<string>()), "empty list"));

                File.Delete(path);
                CreateLegacy(path);
                string conflict = Path.Combine(folder, "validation.xlsx");
                CreateLegacy(conflict, "B6:B1400 G10:I11");
                Unchanged(conflict, () => Refused<InvalidDataException>(conflict));
                Check(PersonalVersionList.Update(path, names), "legacy and reordered columns");
                Verify(path, "H6:H1400", names);
                Check(PersonalVersionList.Update(path, new[] { "下个版本" }), "replace options");
                Verify(path, "H6:H1400", "下个版本");
                Check(PersonalVersionList.Update(path, Array.Empty<string>()), "clear legacy list");
                Verify(path, "H6:H1400");
                using (var file = SpreadsheetDocument.Open(path, false))
                {
                    var input = file.WorkbookPart.WorksheetParts.Single(p =>
                        p.Worksheet.Descendants<Cell>().Any(c => c.CellReference == "H1400"));
                    var cells = input.Worksheet.Descendants<Cell>().ToDictionary(c => c.CellReference.Value);
                    Check(cells["H1400"].InnerText == "历史版本" && cells["E1400"].InnerText == "示例组"
                        && cells["F1400"].InnerText == "原备注", "existing personal data retained");
                }

                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "团队排期.xlsx"), path, true);
                Unchanged(path, () => Refused<InvalidDataException>(path));
                TestAutomaticSync(folder);
                Console.WriteLine("OK  Personal version dropdown, legacy rows, no-op, locking and team protection");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void TestAutomaticSync(string folder)
        {
            string team = Path.Combine(folder, "team.xlsx");
            string other = Path.Combine(folder, "team-2.xlsx");
            string personal = Path.Combine(folder, "local.xlsx");
            File.Copy(Preferences.Template(WorkbookKind.Team), team);
            File.Copy(Preferences.Template(WorkbookKind.Team), other);
            File.Copy(Preferences.Template(WorkbookKind.Personal), personal);
            PersonalVersionList.Update(personal, new[] { "旧选项" });
            var prefs = new Preferences { TeamPath = team, PersonalPath = personal };
            using (var store = new ScheduleStore())
            using (var sync = new VersionListSync(store, prefs))
            {
                // Excel permits snapshot reads, but keeps an open write handle.
                var before = File.ReadAllBytes(personal);
                using (File.Open(personal, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    store.Observe(prefs);
                    Runner.Wait(() => sync.Notice?.Contains("关闭个人表") == true);
                    Check(store.LastRead.HasValue && store.Error == "", "both sources readable during edit");
                }
                Check(before.SequenceEqual(File.ReadAllBytes(personal)), "editing prevents automatic rewrite");
                void Synced(Schedule previous, string version)
                {
                    Runner.Wait(() => store.Personal.Data != previous && store.Error == "" && sync.Pending.IsCompleted &&
                        string.IsNullOrEmpty(sync.Notice) && store.Team.Data.Versions.SingleOrDefault()?.Name == version);
                    Verify(personal, "D6:D1005", version);
                }
                Synced(store.Personal.Data, "示例 1.0");

                var prior = store.Personal.Data;
                File.Copy(team, team + ".tmp");
                using (var doc = SpreadsheetDocument.Open(team + ".tmp", true))
                {
                    var part = doc.WorkbookPart;
                    var versions = part.Workbook.Sheets.Elements<Sheet>().Single(s => s.Name == "版本排期");
                    var sheet = ((WorksheetPart)part.GetPartById(versions.Id)).Worksheet;
                    var name = sheet.Descendants<Cell>().Single(c => c.CellReference == "B6");
                    name.DataType = CellValues.String;
                    name.CellValue = new CellValue("2.20");
                }
                File.Replace(team + ".tmp", team, null);
                Synced(prior, "2.20");

                prior = store.Personal.Data;
                var selection = prefs.SelectWorkbook(WorkbookKind.Team, other);
                Runner.Wait(() => selection.IsCompleted);
                selection.GetAwaiter().GetResult();
                store.Team.Observe(prefs.TeamPath);
                Synced(prior, "示例 1.0");

                // Pump past both a watcher cycle and a retry with matching choices.
                Unchanged(personal, () => {
                    var elapsed = Stopwatch.StartNew();
                    var snapshot = store.Personal.Data;
                    store.Refresh();
                    Runner.Wait(() => elapsed.ElapsedMilliseconds >= 2300 && store.Personal.Data != snapshot && sync.Pending.IsCompleted);
                    Check(store.Error == "" && string.IsNullOrEmpty(sync.Notice), "stable automatic sync");
                });
            }
        }

        private static void Unchanged(string path, Action action)
        {
            var before = File.ReadAllBytes(path);
            var stamp = File.GetLastWriteTimeUtc(path);
            action();
            Check(stamp == File.GetLastWriteTimeUtc(path) && File.ReadAllBytes(path).SequenceEqual(before),
                "source must not be rewritten");
        }

        private static void Refused<T>(string path) where T : Exception
        {
            try { PersonalVersionList.Update(path, new[] { "拒绝写入" }); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected refusal: " + typeof(T).Name);
        }

        private static void Verify(string path, string range, params string[] names)
        {
            using (var file = SpreadsheetDocument.Open(path, false))
            {
                var part = file.WorkbookPart;
                var sheets = part.Workbook.Sheets.Elements<Sheet>().ToArray();
                var cache = sheets.Single(s => s.Name == "日历版本列表");
                Check(cache.State == SheetStateValues.Hidden && sheets.Select(s => s.SheetId.Value).Distinct().Count() == sheets.Length,
                    "hidden sheet and unique identifiers");
                var values = ((WorksheetPart)part.GetPartById(cache.Id)).Worksheet.Descendants<Cell>().ToList();
                Check(values.All(c => c.CellFormula == null) && values.Select(c => c.InnerText).SequenceEqual(names),
                    "choices stored as text");
                var defined = part.Workbook.DefinedNames.Elements<DefinedName>().Single(n => n.Name == "ProjectCalendarVersions");
                Check(defined.LocalSheetId == null && defined.Text == "'日历版本列表'!$A$1:$A$" + Math.Max(1, names.Length),
                    "workbook-scoped range");
                var personal = sheets.Single(s => s.Name == "其他节点");
                var rules = ((WorksheetPart)part.GetPartById(personal.Id)).Worksheet.Descendants<DataValidation>().ToArray();
                var rule = rules.Single(r => r.Formula1?.Text == "ProjectCalendarVersions");
                Check(rule.AllowBlank == true && rule.ShowDropDown?.Value != true && rule.Type == DataValidationValues.List
                    && rule.SequenceOfReferences.InnerText == range, "optional dropdown and correct range");
                Check(rules.Any(r => r.Type == DataValidationValues.Date), "date validation preserved");
            }
        }

        private static void CreateLegacy(string path, string dateRange = "B6:B1400")
        {
            using (var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook))
            {
                var part = doc.AddWorkbookPart();
                var input = part.AddNewPart<WorksheetPart>();
                part.Workbook = new Workbook(new Sheets(new Sheet {
                    Name = "其他节点", SheetId = 9, Id = part.GetIdOfPart(input)
                }));
                Cell Label(string id, string text) => new Cell(new InlineString(new Text(text))) {
                    CellReference = id, DataType = CellValues.InlineString
                };
                var header = new Row(Label("B5","日期"), Label("C5","节点名称"), Label("E5","负责人"),
                    Label("F5","备注"), Label("H5","所属版本")) { RowIndex = 5 };
                var task = new Row(Label("B1400","2027-01-05"), Label("C1400","示例节点"), Label("E1400","示例组"),
                    Label("F1400","原备注"), Label("H1400","历史版本")) { RowIndex = 1400 };
                var date = new DataValidation(new Formula1("1"), new Formula2("2958465")) {
                    Type = DataValidationValues.Date,
                    SequenceOfReferences = new ListValue<StringValue> { InnerText = dateRange }
                };
                input.Worksheet = new Worksheet(new SheetData(header, task), new DataValidations(date) { Count = 1 });
            }
        }
    }
}
