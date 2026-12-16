using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ProjectCalendar.Core;

namespace ProjectCalendar
{
    internal sealed class WeeklyTodos
    {
        private readonly string file;
        private readonly Dictionary<Milestone, string> identities = new Dictionary<Milestone, string>();
        private HashSet<string> completed;
        private DateTime monday;
        private IReadOnlyList<Milestone> throughSunday = Array.Empty<Milestone>();
        private IReadOnlyList<Milestone> future = Array.Empty<Milestone>();

        internal IReadOnlyList<Milestone> Items { get; private set; } = Array.Empty<Milestone>();
        internal int DoneCount => Items.Count(Done);
        internal IReadOnlyList<Milestone> Remaining { get; private set; } = Array.Empty<Milestone>();

        internal bool IsCarryover(Milestone item) => item.Date < monday;

        private void FilterTasks()
        {
            // Keep the original date and identity as unfinished work crosses week boundaries.
            Items = throughSunday.Where(item => !IsCarryover(item) || !Done(item)).ToList().AsReadOnly();
            Remaining = future.Where(item => !Done(item)).ToList().AsReadOnly();
        }

        internal WeeklyTodos(string storageFile = null)
        {
            file = storageFile == null
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ProjectCalendar", "todos.xml")
                : Path.GetFullPath(storageFile);
            try { completed = Read(); }
            catch (IOException) { completed = new HashSet<string>(); }
            catch (UnauthorizedAccessException) { completed = new HashSet<string>(); }
        }

        internal void Sync(string workbookPath, Schedule schedule, DateTime today)
        {
            monday = today.Date.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            // Schedule already orders by day and preserves worksheet order among custom entries.
            var personal = (schedule ?? Schedule.Empty).Milestones.Where(m =>
                m.Kind == MilestoneKind.Custom && !string.IsNullOrWhiteSpace(m.Title)).ToList();
            throughSunday = personal.TakeWhile(m => (m.Date - monday).Days < 7).ToList().AsReadOnly();
            future = personal.Skip(throughSunday.Count).ToList().AsReadOnly();
            identities.Clear();

            string book = string.IsNullOrWhiteSpace(workbookPath) ? "" : Path.GetFullPath(workbookPath).ToUpperInvariant();
            var occurrences = new Dictionary<string, int>();
            using (var hash = SHA256.Create())
            {
                foreach (var item in personal)
                {
                    // Identical rows have no source ID. Only these need their occurrence
                    // number, so unrelated insertions and sorting do not change other keys.
                    string row = string.Join("\0", book, item.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                        item.Title, item.VersionName, item.Owner, item.Note);
                    occurrences.TryGetValue(row, out int index);
                    occurrences[row] = index + 1;
                    byte[] bytes = Encoding.UTF8.GetBytes(row + "\0" + index.ToString(CultureInfo.InvariantCulture));
                    identities[item] = Convert.ToBase64String(hash.ComputeHash(bytes));
                }
            }
            FilterTasks();
        }

        internal bool Done(Milestone item) =>
            item != null && identities.TryGetValue(item, out string key) && completed.Contains(key);

        internal Milestone Next(Schedule data, DateTime from, ProjectVersion version = null) =>
            (version?.Milestones ?? data.Milestones).FirstOrDefault(m => m.Date >= from.Date && !Done(m));

        internal void Toggle(Milestone item)
        {
            if (item == null || !identities.TryGetValue(item, out string key)) return;
            // Keep the visible snapshot unchanged until the atomic replacement succeeds.
            var next = Read();
            if (completed.Contains(key)) next.Remove(key);
            else next.Add(key);
            Save(next);
            completed = next;
            FilterTasks();
        }

        private HashSet<string> Read()
        {
            var keys = new HashSet<string>();
            if (!File.Exists(file)) return keys;
            try
            {
                using (var stream = File.OpenRead(file))
                using (var xml = XmlReader.Create(stream, new XmlReaderSettings { XmlResolver = null }))
                {
                    var root = XElement.Load(xml);
                    foreach (var row in root.Elements("done"))
                    {
                        string id = (string)row.Attribute("id");
                        if (id?.Length == 44) keys.Add(id);
                    }
                }
            }
            catch (XmlException) { /* Empty or malformed local state can be rebuilt on the next click. */ }
            return keys;
        }

        private void Save(HashSet<string> keys)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var root = new XElement("todos", keys.Select(id => new XElement("done", new XAttribute("id", id))));
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    root.Save(stream, SaveOptions.DisableFormatting);
                    stream.Flush(true);
                }
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
