using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private string ExhibitFrame(FestivalExhibit entry)
    {
        if (entry.Image == "resident" && entry.Producer is { } source)
        {
            var line = TinyFarmNursery.Line(game.State, source.Home, source.HomeDay);
            return FamilyFrame(source.Home, true, line.Coat);
        }
        return entry.Image;
    }

    private void PresentContest(NativeLayerFrameContext context)
    {
        string empty = game.BrowsingAwards ? "show-album" : "show-trophy";
        Draw(game.Exhibit is { } entry ? ExhibitFrame(entry) : empty, 246, 313, 219);
        if (game.Judged is { } award)
        {
            Draw("show-" + award.Ribbon, 365, 385, 106);
        }

        void Draw(string image, float x, float y, float size)
        {
            var frame = village.Frame(image);
            float fit = size / Math.Max(frame.Width, frame.Height);
            float width = frame.Width * fit;
            float height = frame.Height * fit;
            LogIllustration(context, image, new Native2DRect(x - width / 2, y - height / 2, width, height));
        }
    }

    private void AddShow(TimeSpan elapsed)
    {
        var state = game.State;
        if (!TinyFarmShow.Enabled(state))
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        VillageProp("ring", "show-arch", 13.37, 8.68, elapsed, depth: 6.90, size: .91);
        VillageProp("judges", "show-table", 16.43, 6.47, elapsed);
        if (TinyFarmContests.Result(state, TinyFarmShow.Id, TinyFarmShow.Ring, day) is { } award)
        {
            VillageProp("parade", ExhibitFrame(award.Entry), 13.37, 9.23, elapsed);
            VillageProp("prize", "show-" + award.Ribbon, 14.1, 9.32, elapsed, size: .72);
        }
        else
        {
            VillageProp("pennant", "show-flag", 14.51, 9.28, elapsed);
        }
    }
}
