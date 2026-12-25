using Aurelian.Audio;
using InputMan.Core;
using TinyFarm.Core;
using TinyFarm.Runtime;

namespace TinyFarm.InputMan;

public enum FestivalButton { Bells, Table, Lanterns, Judging, Wait, Begin, Low, High, First, Second, Third }

public sealed partial class TinyFarmGame
{
    private bool programmeSelected;
    public bool ProgrammeOpen => programmeSelected && !ContestOpen;
    public FestivalActivity Activity { get; private set; }
    public int FestivalIndex { get; private set; }
    public string? Peal { get; private set; }
    public int UntilActivity => Math.Max(0, TinyFarmFestival.Opens(Activity) - State.Minute % 1440);
    public FestivalDay Celebration => TinyFarmFestival.Today(State);
    public FestivalSeason SeasonFair => TinyFarmFestival.Season(State);
    public IReadOnlyList<FestivalChoice> FestivalOptions =>
        Activity == FestivalActivity.Table ? TinyFarmFestival.Guests : TinyFarmFestival.Wishes;

    public FestivalChoice? JoinedChoice
    {
        get
        {
            var day = Celebration;
            if (!day.Joined(Activity))
            {
                return null;
            }
            string answer = Activity switch
            {
                FestivalActivity.Table => day.Guest!,
                FestivalActivity.Lanterns => day.Wish!,
                _ => SeasonFair.Peal
            };
            return TinyFarmFestival.Choice(State, Activity, answer);
        }
    }

    private FestivalActivity CurrentActivity()
    {
        int time = State.Minute % 1440;
        if (time >= TinyFarmFestival.Dusk)
        {
            return FestivalActivity.Lanterns;
        }
        return time >= TinyFarmFestival.Noon ? FestivalActivity.Table : FestivalActivity.Bells;
    }

    private void ShowProgramme(FestivalActivity activity)
    {
        programmeSelected = true;
        Activity = activity;
        FairNotice = "";
        FestivalIndex = 0;
        Peal = null;
        ConfirmEntry = false;
    }

    public FestivalButton[] FestivalActions()
    {
        if (Celebration.Joined(Activity))
        {
            return [];
        }
        if (UntilActivity > 0)
        {
            return [FestivalButton.Wait];
        }
        if (Activity != FestivalActivity.Bells)
        {
            return [FestivalButton.First, FestivalButton.Second, FestivalButton.Third];
        }
        return Peal is null ? [FestivalButton.Begin] : [FestivalButton.Low, FestivalButton.High];
    }

    private void HandleFestivalInput(InputFrame input)
    {
        bool left = input.WasPressed(GameControls.UiLeft);
        if (left || input.WasPressed(GameControls.UiRight))
        {
            int next = (int)Activity + (left ? -1 : 1);
            if (next < 0 || next > (int)FestivalActivity.Lanterns)
            {
                UseFestivalButton(FestivalButton.Judging);
                return;
            }
            ShowProgramme((FestivalActivity)next);
        }
        var actions = FestivalActions();
        if (actions.Length == 0)
        {
            return;
        }
        bool up = input.WasPressed(GameControls.UiUp);
        if (up || input.WasPressed(GameControls.UiDown))
        {
            FestivalIndex = (FestivalIndex + actions.Length + (up ? -1 : 1)) % actions.Length;
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            UseFestivalButton(actions[FestivalIndex]);
        }
    }

    private void WaitForActivity(int minutes)
    {
        while (minutes > 0)
        {
            int step = Math.Min(240, minutes);
            if (Execute(new WaitIntent(step)).Results[0].Status != IntentResultStatus.Accepted)
            {
                FairNotice = "Could not advance the clock.";
                return;
            }
            minutes -= step;
        }
        FairNotice = $"The clock reads {TinyFarmCommerce.Clock(State.Minute)}.";
    }

    private void UseFestivalButton(FestivalButton button)
    {
        switch (button)
        {
            case FestivalButton.Bells:
            case FestivalButton.Table:
            case FestivalButton.Lanterns:
                ShowProgramme((FestivalActivity)button);
                return;
            case FestivalButton.Judging:
                programmeSelected = false;
                FairFocus = FairChoiceAvailable(FairChoice.Enter) ? FairChoice.Enter : FairChoice.Programme;
                FairNotice = "";
                return;
        }
        var actions = FestivalActions();
        int index = Array.IndexOf(actions, button);
        if (index < 0)
        {
            return;
        }
        if (button == FestivalButton.Wait)
        {
            WaitForActivity(UntilActivity);
            return;
        }
        if (button == FestivalButton.Begin)
        {
            Peal = "";
            FairNotice = "";
            return;
        }
        string answer;
        if (Activity == FestivalActivity.Bells)
        {
            bool high = button == FestivalButton.High;
            var sound = high ? TinyFarmAudioAssets.FerryBell : TinyFarmAudioAssets.ChapelBell;
            var id = new AudioEventId($"{FeedbackEpoch}:ferry:{AudioEvents++}");
            PendingAudio.Enqueue(new AudioCue(id, sound, AudioBusId.Sfx, Volume: .65f));
            Peal += high ? "H" : "L";
            if (!SeasonFair.Peal.StartsWith(Peal, StringComparison.Ordinal))
            {
                Peal = null;
                FestivalIndex = 0;
                FairNotice = "Nell catches the rope. Take another look and try again.";
                return;
            }
            if (Peal.Length < SeasonFair.Peal.Length)
            {
                return;
            }
            answer = Peal;
            Peal = null;
            FestivalIndex = 0;
        }
        else
        {
            answer = FestivalOptions[index].Key;
        }
        var result = Execute(new FestivalIntent(Celebration.Day, Activity, answer)).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            FairNotice = "Someone is still on the way. Return to the square and give them a moment.";
            return;
        }
        var joined = result.Events[0];
        string name = State.Actor(joined.Target!.Value).Name;
        string bonus = joined.Amount == 0 ? "Kindred spirit" : $"+{joined.Amount} friendship";
        FairNotice = $"{name}   /   {bonus}";
        Status = FairNotice;
    }
}
