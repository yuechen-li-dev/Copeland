namespace TinyFarm.Core;

public static class TinyFarmShowContent
{
    public static TinyFarmDefinitions Load(params VillageContest[] additional)
    {
        var source = TinyFarmNurseryContent.Load();
        var calendar = new ContestCalendar([TinyFarmShow.Programme, .. additional]);
        var windows = source.Schedules.Windows.ToList();
        var residents = windows.Select(window => window.Actor).ToHashSet();
        foreach (var contest in calendar.Events)
        {
            var date = contest.Event;
            source.Scenes.Get(date.Venue);
            foreach (var slot in contest.Classes)
            {
                if (!residents.Contains(slot.Judge))
                {
                    throw new InvalidDataException($"Unknown judge for {date.Id}/{slot.Id}.");
                }
                if (slot.Station is not SceneAnchorId station)
                {
                    continue;
                }
                if (source.Scenes.GetAnchor(station).Scene != date.Venue)
                {
                    throw new InvalidDataException($"Judge station outside {date.Id}.");
                }
                windows.Add(new TinyFarmScheduleWindow(slot.Judge, TinyFarmScheduleDay.On(date),
                    date.Opens, date.Closes, station, 210, $"Judge {slot.Title} at {date.Title}"));
            }
        }
        var candidates = source.Schedules.Candidates;
        TinyFarmScheduleCatalog.Validate(windows, candidates, residents, source.Scenes);
        var schedules = new TinyFarmScheduleCatalog(windows, candidates, source.Schedules.ContinuousTravel);
        string extension = string.Concat(additional.Select(row => ";event=" + row.Event.Id));
        return new TinyFarmDefinitions(TinyFarmShow.Prefix + source.Identity + extension, source.Items, source.Crops,
            source.Scenes, source.SceneContent, schedules, source.ScheduleContent, source.ForageNodes,
            source.CookingRecipes, source.Trees, source.Enemies)
        {
            ChooseBarnGoal = source.ChooseBarnGoal,
            ChooseWoolGoal = source.ChooseWoolGoal,
            Contests = calendar
        };
    }
}
