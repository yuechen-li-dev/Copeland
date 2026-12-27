using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public int GuideIndex { get; private set; }
    public WildPatch? GuidePatch => GuideIndex == 0 ? null : TinyFarmWild.Patches[GuideIndex - 1];

    private static int GuideNumber(ProductId id)
    {
        for (int i = 0; i < TinyFarmWild.Patches.Count; i++)
        {
            if (TinyFarmWild.Patches[i].Item.Id == id)
            {
                return i + 1;
            }
        }
        return 0;
    }

    private int PendingPage()
    {
        var book = TinyFarmNaturalist.Book(State);
        foreach (var patch in TinyFarmWild.Patches)
        {
            if (book.Find(patch.Item.Id) is { Known: false })
            {
                return GuideNumber(patch.Item.Id);
            }
        }
        return 0;
    }

    private void HandleGuide(AlmanacButton button)
    {
        if (button is AlmanacButton.Previous or AlmanacButton.Next)
        {
            int count = TinyFarmWild.Patches.Count + 1;
            int step = button == AlmanacButton.Next ? 1 : -1;
            GuideIndex = (GuideIndex + step + count) % count;
            return;
        }
        if (button == AlmanacButton.Index)
        {
            GuideIndex = 0;
            return;
        }
        if (button is not (AlmanacButton.Primary or AlmanacButton.Alternative))
        {
            return;
        }
        var book = TinyFarmNaturalist.Book(State);
        var patch = GuidePatch;
        bool near = TinyFarmNaturalist.NearRowan(State);
        if (near && book.Met == 0)
        {
            if (Execute(new StudyIntent(StudyAction.Meet)).Results[0].Status == IntentResultStatus.Accepted)
            {
                GuideIndex = PendingPage();
                AlmanacNotice = "Rowan   /   Bring me a sketch. You can keep the whole harvest.";
            }
            return;
        }
        if (patch is null || book.Find(patch.Item.Id) is not { Known: false })
        {
            GuideIndex = PendingPage();
            if (GuideIndex == 0 && patch is null)
            {
                GuideIndex = 1;
            }
            return;
        }
        if (book.Met == 0 || !near && book.Rank < 2)
        {
            AlmanacNotice = "Visit Rowan in Bramble Glade. Follow the north sign at Riverside.";
            return;
        }
        var action = StudyAction.AskRowan;
        if (!near)
        {
            action = button == AlmanacButton.Primary ? StudyAction.FirstMark : StudyAction.SecondMark;
        }
        var result = Execute(new StudyIntent(action, patch.Item.Id)).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            AlmanacNotice = result.Reason == IntentReason.MarkMismatch
                ? "Look again at the drawing. Your sketch is safe."
                : "Return to Rowan in Bramble Glade.";
            return;
        }
        var updated = TinyFarmNaturalist.Book(State);
        AlmanacNotice = $"{patch.Item.Name} recorded.   {updated.Identified} of 12   /   {GuideLesson(updated)}";
    }

    public static string GuideLesson(FieldBook book) => book.Rank switch
    {
        0 => "2 species unlock Choice picks on rested ground.",
        1 => "4 species unlock identification away from camp.",
        2 => "8 species unlock Prime pairs after rain.",
        3 => "12 species unlock Prime picks on all rested ground.",
        _ => "Survey complete. All rested patches yield Prime finds."
    };
}
