using System.Text.Json;
using System.Text.Json.Nodes;
using Deliverance.Core.Storage;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm;

/// <summary>
/// Saves from the last build before TinyFarm moved onto the shell: TinyFarm's own Deliverance slot
/// "sleeping-spring-a3" in %LOCALAPPDATA%\TinyFarm\saves. On first start the shell imports it into its empty menu slot
/// (see GameSaveSchema.Legacy). Earlier chapters' slots (gate A, A2) and the supper prototype's slot are not imported:
/// their worlds lack the shipping chest agent the current chapters build on.
/// </summary>
internal static class TinyFarmLegacySaves
{
    public const string Slot = "sleeping-spring-a3";

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyFarm", "saves");

    public static TinyFarmSemanticSaveSnapshot? Import(string directory, TinyFarmDefinitions current)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }
        var store = new FileSaveStore(directory);
        if (!store.ExistsAsync(Slot).GetAwaiter().GetResult())
        {
            return null;
        }
        var old = new TinyFarmGame(store, TinyFarmChapter.Shipping);
        if (!old.Load(Slot))
        {
            Console.Error.WriteLine("TinyFarm: the pre-shell save could not be read: " + old.Status);
            return null;
        }
        TinyFarmSemanticSaveSnapshot snapshot = TinyFarmChapterUpgrade.Upgrade(
            old.Persistence.CaptureSnapshot(), old.Definitions.Identity, current.Identity);
        TinyFarmSemanticSaveSnapshot calendar = TinyFarmCalendarContent.Migrate(snapshot, current);
        var giants = TinyFarmGiantContent.Migrate(TinyFarmFieldContent.Migrate(TinyFarmEconomyContent.Migrate(calendar)));
        var fair = TinyFarmFairContent.Migrate(giants);
        if (TinyFarmWild.Enabled(fair.World))
        {
            TinyFarmWildContent.Populate(fair.World);
            TinyFarmWild.Initialise(fair.World);
        }
        return fair with { World = TinyFarmVillageLife.Populate(fair.World, current) };
    }
}

/// <summary>
/// Carries a snapshot into a later chapter. Chapters only add content (recipes, objects, people) on top of the one
/// before, so an earlier chapter's world is valid in a later one once it names the later definitions. Use this in a
/// save migration when a new chapter ships.
/// </summary>
public static class TinyFarmChapterUpgrade
{
    public static JsonNode AddCommerce(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmCommerce.Prefix);

    public static JsonNode AddWild(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var upgraded = UpgradeVillage(node, current, TinyFarmWild.Prefix).Deserialize(type)!;
        TinyFarmWildContent.Populate(upgraded.World);
        return JsonSerializer.SerializeToNode(upgraded, type)!;
    }

    public static JsonNode AddGuide(JsonNode node)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var snapshot = node.Deserialize(type) ?? throw new InvalidDataException("Empty naturalist save.");
        TinyFarmNaturalist.CarryForward(snapshot.World);
        return JsonSerializer.SerializeToNode(snapshot, type)!;
    }

    public static JsonNode AddRain(JsonNode node)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var snapshot = node.Deserialize(type) ?? throw new InvalidDataException("Empty woodland save.");
        TinyFarmWild.Initialise(snapshot.World);
        return JsonSerializer.SerializeToNode(snapshot, type)!;
    }

    public static JsonNode AddShow(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmShow.Prefix);

    public static JsonNode AddNursery(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmNursery.Prefix);

    public static JsonNode AddGuild(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmGuild.Prefix);

    public static JsonNode AddWoodland(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmWoodland.Prefix);

    public static JsonNode AddWool(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmWool.Prefix);

    public static JsonNode AddDairy(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmDairy.Prefix);

    public static JsonNode AddGrazing(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmGrazing.Prefix);

    public static JsonNode AddBarn(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmBarn.Prefix);

    public static JsonNode AddPasture(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var saved = UpgradeVillage(node, current, TinyFarmPasture.Prefix).Deserialize(type)!;
        TinyFarmPasture.Invite(saved.World, TinyFarmCommerce.Today(saved.World));
        return JsonSerializer.SerializeToNode(saved, type)!;
    }

    public static JsonNode AddBreakfast(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmBreakfast.Prefix);

    public static JsonNode AddProvisioner(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var renamed = UpgradeVillage(node, current, TinyFarmProvisioner.Prefix).Deserialize(type)!;
        var world = TinyFarmProvisionContent.Populate(renamed.World, current);
        return JsonSerializer.SerializeToNode(renamed with { World = world }, type)!;
    }

    public static JsonNode AddGrand(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmGrand.Prefix);

    public static JsonNode AddCircle(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmCircle.Prefix);

    public static JsonNode AddMaster(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmMaster.Prefix);

    public static JsonNode AddVault(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmVault.Prefix);

    public static JsonNode AddVine(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmVine.Prefix);

    public static JsonNode AddBrewing(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmBrewing.Prefix);

    public static JsonNode AddCultures(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmCultures.Prefix);

    public static JsonNode AddCellar(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmCellar.Prefix);

    public static JsonNode AddFeast(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmFeast.Prefix);

    public static JsonNode AddGlass(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmGlass.Prefix);

    public static JsonNode AddHarbour(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmHarbour.Prefix);

    public static JsonNode AddGold(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmGold.Prefix);

    public static JsonNode AddTable(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmTable.Prefix);

    public static JsonNode AddKitchen(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmKitchen.Prefix);

    public static JsonNode AddExchange(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmExchange.Prefix);

    public static JsonNode AddFerry(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmFerry.Prefix);

    public static JsonNode AddLane(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmLane.Prefix);

    public static JsonNode AddFestival(JsonNode node, TinyFarmDefinitions current) =>
        UpgradeVillage(node, current, TinyFarmFestival.Prefix);

    private static JsonNode UpgradeVillage(JsonNode node, TinyFarmDefinitions current, string prefix)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var snapshot = node.Deserialize(type) ?? throw new InvalidDataException("The village save was empty.");
        if (current.Identity != prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized village campaign.");
        }
        var renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        return JsonSerializer.SerializeToNode(renamed, type)!;
    }

    public static JsonNode AddResidents(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        var snapshot = node.Deserialize(type) ?? throw new InvalidDataException("The village save was empty.");
        if (current.Identity != TinyFarmVillageLife.Prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized fair campaign.");
        }
        var renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        var populated = renamed with { World = TinyFarmVillageLife.Populate(renamed.World, current) };
        return JsonSerializer.SerializeToNode(populated, type)!;
    }

    public static JsonNode AddFair(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        TinyFarmSemanticSaveSnapshot snapshot = node.Deserialize(type)
            ?? throw new InvalidDataException("The giant campaign was empty.");
        if (current.Identity != TinyFarmFairContent.Prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized giant campaign.");
        }
        TinyFarmSemanticSaveSnapshot renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        return JsonSerializer.SerializeToNode(TinyFarmFairContent.Migrate(renamed), type)!;
    }

    public static JsonNode AddGiants(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        TinyFarmSemanticSaveSnapshot snapshot = node.Deserialize(type)
            ?? throw new InvalidDataException("The field campaign was empty.");
        if (current.Identity != TinyFarmGiantContent.Prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized field campaign.");
        }
        TinyFarmSemanticSaveSnapshot renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        return JsonSerializer.SerializeToNode(TinyFarmGiantContent.Migrate(renamed), type)!;
    }

    public static JsonNode AddFields(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        TinyFarmSemanticSaveSnapshot snapshot = node.Deserialize(type)
            ?? throw new InvalidDataException("The economy campaign was empty.");
        if (current.Identity != TinyFarmFieldContent.Prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized economy campaign.");
        }
        TinyFarmSemanticSaveSnapshot renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        return JsonSerializer.SerializeToNode(TinyFarmFieldContent.Migrate(renamed), type)!;
    }

    public static JsonNode AddEconomy(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        TinyFarmSemanticSaveSnapshot snapshot = node.Deserialize(type)
            ?? throw new InvalidDataException("The calendar campaign was empty.");
        if (current.Identity != TinyFarmEconomyContent.Prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized calendar campaign.");
        }
        TinyFarmSemanticSaveSnapshot renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        return JsonSerializer.SerializeToNode(TinyFarmEconomyContent.Migrate(renamed), type)!;
    }

    public static JsonNode AddCalendar(JsonNode node, TinyFarmDefinitions current)
    {
        var type = TinyFarmDeliverancePersistence.SnapshotJson;
        TinyFarmSemanticSaveSnapshot snapshot = node.Deserialize(type)
            ?? throw new InvalidDataException("The pre-calendar campaign was empty.");
        if (current.Identity != TinyFarmCalendarContent.Prefix + snapshot.DefinitionHash
            || snapshot.World.DefinitionSetId != snapshot.DefinitionHash)
        {
            throw new InvalidDataException("Unrecognized pre-calendar campaign.");
        }
        TinyFarmSemanticSaveSnapshot renamed = Upgrade(snapshot, snapshot.DefinitionHash, current.Identity);
        return JsonSerializer.SerializeToNode(TinyFarmCalendarContent.Migrate(renamed, current), type)!;
    }

    public static TinyFarmSemanticSaveSnapshot Upgrade(TinyFarmSemanticSaveSnapshot snapshot, string fromIdentity, string toIdentity)
    {
        if (fromIdentity == toIdentity)
        {
            return snapshot;
        }
        if (!toIdentity.EndsWith(";" + fromIdentity, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A TinyFarm save can only move forward to a chapter built on its own.");
        }
        string json = JsonSerializer.Serialize(snapshot, TinyFarmDeliverancePersistence.SnapshotJson);
        // Every occurrence is a whole JSON string: the snapshot's definition hash and the world's definition set.
        string from = JsonSerializer.Serialize(fromIdentity);
        string to = JsonSerializer.Serialize(toIdentity);
        return JsonSerializer.Deserialize(json.Replace(from, to, StringComparison.Ordinal), TinyFarmDeliverancePersistence.SnapshotJson)
            ?? throw new InvalidDataException("The upgraded TinyFarm save was empty.");
    }
}
