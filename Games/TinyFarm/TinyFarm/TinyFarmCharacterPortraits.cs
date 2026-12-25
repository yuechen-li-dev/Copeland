using Aurelian.GameWorld2D;
using TinyFarm.Core;

namespace TinyFarm.Native;

/// <summary>Character identity art. Human versus scheduled control does not select a different portrait.</summary>
internal sealed class TinyFarmCharacterPortraits
{
    private readonly Dictionary<string, SpriteAtlasResource> resources = new(StringComparer.Ordinal);

    public SpriteAtlasResource Memories { get; }
    public SpriteAtlasResource LaneMemories { get; }

    public TinyFarmCharacterPortraits(string assetDirectory)
    {
        Memories = TinyFarmM24Assets.LoadResource("friends:memories",
            Path.Combine(assetDirectory, "characters", "memories-v3.png"),
            "62e31f0e05a9edf7da48fbfa2ff570dc84b60222cbe999770ca10d4e0cfcd39d", SpriteSampling.Linear);
        LaneMemories = TinyFarmM24Assets.LoadResource("friends:lane-memories",
            Path.Combine(assetDirectory, "art", "lane", "memories.png"),
            "76618f81126125a97c6d91de302209e4b75cf41d80e87fd5409ba8dc784410bd", SpriteSampling.Linear);
        Add(assetDirectory, "ada", "ada-v2",
            "949300067804d07adbf969c8bc3bbd0f91516a9ee9e96980752524f42b700282");
        Add(assetDirectory, "bram", "bram-v2",
            "6ec3edd0a9cee669d98c6ce13afee78570e175799da2e2da79017cf398dadff8");
        Add(assetDirectory, "hilda", "hilda-l1",
            "58af00eeae454b8ddfcd704c21ccb0561c6d959d4ff3e5ffcaf9dd53c0e12d5e");
        Add(assetDirectory, "iona", "iona-v6",
            "079379221c9abf47347e304fe147a415f6c4359c7b406938181d59a982bb852f");
        Add(assetDirectory, "corin", "corin-v6",
            "cb8b44f11f23d0e5f05f2afd26e4acba341cd680aea9077035f97d55e05d6fa0");
        Add(assetDirectory, "nell", "nell-v2",
            "5f459da3f8d5cc3b40240640cb77c75ee3e54dab5ea1b8db4bb4bc7aadddadaa");
        Add(assetDirectory, TinyFarmIds.Player.Value, "gardener-v1",
            "3ee1633f6a08225f7386b8ea7554c312a700cedd75317ced559dc6c6d320a812");
        Add(assetDirectory, TinyFarmIds.Mara.Value, "mara-v1",
            "ac55e0807d72338c22491e35c19bce6e4db3ca7f74bc9ff96e6210a6a1b0e0e8");
        Add(assetDirectory, TinyFarmIds.Elias.Value, "elias-v1",
            "d9fe84cbc6a863948054b3e3ff2e191290da1e22799c87e4a8d63ae8a6520490");
        Add(assetDirectory, TinyFarmIds.Sela.Value, "sela-v1",
            "b4ad07471e75fde9865ff7918e9ed2d6e86c8ded01b0c4882a4cb14a7e90c824");
    }

    public bool TryGet(ActorState actor, out SpriteAtlasResource resource)
    {
        if (TinyFarmAgentPolicy.IsObject(actor))
        {
            resource = null!;
            return false;
        }
        // Reuse the existing authored conversation-sprite key when supplied. Otherwise identity is the stable actor ID,
        // including the Gardener's current legacy ID "player". Do not choose by IsPlayer or controller kind.
        string key = actor.Agent?.Appearance.ConversationSprite ?? actor.Id.Value;
        return resources.TryGetValue(key, out resource!);
    }

    private void Add(string assetDirectory, string key, string folder, string fileHash)
    {
        resources.Add(key, TinyFarmM24Assets.LoadResource("portrait:" + key,
            Path.Combine(assetDirectory, "characters", folder, "portrait.png"), fileHash, SpriteSampling.Linear));
    }
}
