using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectCalendar.Core
{
    public enum MilestoneKind { Art, Branch, Preview, Release, Custom }

    public sealed class Milestone
    {
        public DateTime Date { get; }
        public string Title { get; }
        public string VersionName { get; }
        public string Owner { get; }
        public string Note { get; }
        public MilestoneKind Kind { get; }

        internal Milestone(DateTime date, string title, MilestoneKind kind, string versionName,
            string owner = "", string note = "")
        {
            Date = date.Date;
            Title = title;
            VersionName = versionName;
            Owner = owner;
            Note = note;
            Kind = kind;
        }
    }

    public sealed class ProjectVersion
    {
        public string Name { get; }
        public DateTime Start { get; }
        public DateTime Release { get; }
        public int TotalDays => (Release - Start).Days;
        public IReadOnlyList<Milestone> Milestones { get; }

        // Linked tasks stay in the full agenda but never replace a release stage.
        internal Milestone NextStage(DateTime today) =>
            Milestones.FirstOrDefault(m => m.Kind != MilestoneKind.Custom && m.Date >= today.Date);

        internal ProjectVersion(string name, DateTime start, DateTime release, IEnumerable<Milestone> milestones)
        {
            Name = name;
            Start = start;
            Release = release;
            Milestones = milestones.OrderBy(m => m.Date).ToList().AsReadOnly();
        }
    }

    // Both windows can keep displaying an immutable snapshot while either workbook reloads.
    public sealed class Schedule
    {
        public static Schedule Empty { get; } = new Schedule(new List<ProjectVersion>(),
            new List<Milestone>(), new Dictionary<DateTime, DayInfo>());

        public IReadOnlyList<ProjectVersion> Versions { get; }
        public IReadOnlyList<Milestone> Milestones { get; }
        private readonly Dictionary<DateTime, IReadOnlyList<Milestone>> byDate;
        private readonly IReadOnlyDictionary<DateTime, string> backgrounds;
        private readonly WorkCalendar calendar;

        internal Schedule(List<ProjectVersion> versions, List<Milestone> milestones,
            Dictionary<DateTime, DayInfo> overrides, Dictionary<DateTime, string> backgrounds = null)
            : this(versions, milestones, new WorkCalendar(overrides),
                backgrounds == null ? new Dictionary<DateTime, string>() : new Dictionary<DateTime, string>(backgrounds))
        {
        }

        private Schedule(IEnumerable<ProjectVersion> versions, IEnumerable<Milestone> milestones,
            WorkCalendar calendar, IReadOnlyDictionary<DateTime, string> backgrounds)
        {
            Versions = versions.OrderBy(v => v.Release).ThenBy(v => v.Start).ToList().AsReadOnly();
            Milestones = milestones.OrderBy(m => m.Date).ThenBy(m => m.Kind).ToList().AsReadOnly();
            byDate = Milestones.GroupBy(m => m.Date)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<Milestone>)g.ToList().AsReadOnly());
            this.backgrounds = backgrounds;
            this.calendar = calendar;
        }

        public static Schedule Merge(Schedule team, Schedule personal)
        {
            if (team == null) throw new ArgumentNullException(nameof(team));
            if (personal == null) throw new ArgumentNullException(nameof(personal));

            // Rebuild associations on every merge. A previously merged snapshot may
            // still contain tasks from a different personal file or an older save.
            var tasks = personal.Milestones.Where(m => m.Kind == MilestoneKind.Custom);
            var linked = tasks.ToLookup(m => m.VersionName, StringComparer.OrdinalIgnoreCase);
            var versions = team.Versions.Select(v => new ProjectVersion(v.Name, v.Start, v.Release,
                v.Milestones.Where(m => m.Kind != MilestoneKind.Custom).Concat(linked[v.Name])));
            var stages = team.Milestones.Where(m => m.Kind != MilestoneKind.Custom);
            return new Schedule(versions, stages.Concat(tasks), team.calendar, personal.backgrounds);
        }

        public IReadOnlyList<Milestone> On(DateTime date) =>
            byDate.TryGetValue(date.Date, out var items) ? items : Array.Empty<Milestone>();

        // Empty means automatic styling. The explicit value "无底色" suppresses it.
        public string Background(DateTime date) =>
            backgrounds.TryGetValue(date.Date, out var color) ? color : "";

        // Keep the release visible on its own day, even though it is excluded from workdays.
        public ProjectVersion Current(DateTime today) =>
            Versions.FirstOrDefault(v => v.Start <= today.Date && today.Date <= v.Release);

        public Milestone Next(DateTime today, ProjectVersion version = null) =>
            (version?.Milestones ?? Milestones).FirstOrDefault(m => m.Date >= today.Date);

        public DayInfo Day(DateTime date) => calendar.Day(date.Date);
        public Holiday NextHoliday(DateTime today) => calendar.NextHoliday(today.Date);
        public int Workdays(DateTime start, DateTime end) => calendar.Workdays(start.Date, end.Date);
        public bool IsEstimated(DateTime start, DateTime end) => calendar.IsEstimated(start.Date, end.Date);
    }
}
