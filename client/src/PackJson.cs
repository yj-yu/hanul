using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
using Hanul.Sim.Content;

namespace Hanul.Client;

// The iOS runtime cannot dynamically construct a reader for each new content category.
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(BuiltinActionDef))]
[JsonSerializable(typeof(IntentDef))]
[JsonSerializable(typeof(TopicDef))]
[JsonSerializable(typeof(AchievementDef))]
[JsonSerializable(typeof(ActivityDef))]
[JsonSerializable(typeof(AffairDef))]
[JsonSerializable(typeof(AgeDef))]
[JsonSerializable(typeof(AimDef))]
[JsonSerializable(typeof(AmbitionDef))]
[JsonSerializable(typeof(AspirationDef))]
[JsonSerializable(typeof(BackgroundDef))]
[JsonSerializable(typeof(BlocDef))]
[JsonSerializable(typeof(BloodTraitDef))]
[JsonSerializable(typeof(BookDef))]
[JsonSerializable(typeof(BookSetDef))]
[JsonSerializable(typeof(BreedDef))]
[JsonSerializable(typeof(BuildingDef))]
[JsonSerializable(typeof(Calendar))]
[JsonSerializable(typeof(CallingDef))]
[JsonSerializable(typeof(CampGameDef))]
[JsonSerializable(typeof(CardRivalDef))]
[JsonSerializable(typeof(ChatterDef))]
[JsonSerializable(typeof(CityTierDef))]
[JsonSerializable(typeof(ClassDef))]
[JsonSerializable(typeof(CommodityDef))]
[JsonSerializable(typeof(Continent))]
[JsonSerializable(typeof(CourtEventDef))]
[JsonSerializable(typeof(CraftDef))]
[JsonSerializable(typeof(Culture))]
[JsonSerializable(typeof(CustomsDef))]
[JsonSerializable(typeof(DistrictDef))]
[JsonSerializable(typeof(DoctrineDef))]
[JsonSerializable(typeof(DojoDef))]
[JsonSerializable(typeof(EdictDef))]
[JsonSerializable(typeof(EncounterDef))]
[JsonSerializable(typeof(EstateDef))]
[JsonSerializable(typeof(FacetDef))]
[JsonSerializable(typeof(FaithDef))]
[JsonSerializable(typeof(FaithFamilyDef))]
[JsonSerializable(typeof(FeastDef))]
[JsonSerializable(typeof(FeastIncidentDef))]
[JsonSerializable(typeof(FeatDef))]
[JsonSerializable(typeof(FestivalDef))]
[JsonSerializable(typeof(FocusDef))]
[JsonSerializable(typeof(Folk))]
[JsonSerializable(typeof(FowlDef))]
[JsonSerializable(typeof(Good))]
[JsonSerializable(typeof(GuildDef))]
[JsonSerializable(typeof(HabitDef))]
[JsonSerializable(typeof(HardshipDef))]
[JsonSerializable(typeof(InteractionDef))]
[JsonSerializable(typeof(ItemDef))]
[JsonSerializable(typeof(ItemSetDef))]
[JsonSerializable(typeof(KindnessDef))]
[JsonSerializable(typeof(LandmarkDef))]
[JsonSerializable(typeof(LandscapeDef))]
[JsonSerializable(typeof(LawDef))]
[JsonSerializable(typeof(LawGroupDef))]
[JsonSerializable(typeof(LegendDef))]
[JsonSerializable(typeof(LifestyleDef))]
[JsonSerializable(typeof(LoreDef))]
[JsonSerializable(typeof(MonsterDef))]
[JsonSerializable(typeof(OathDef))]
[JsonSerializable(typeof(OfficeDef))]
[JsonSerializable(typeof(OmenDef))]
[JsonSerializable(typeof(PackManifest))]
[JsonSerializable(typeof(PasserDef))]
[JsonSerializable(typeof(PoemDef))]
[JsonSerializable(typeof(PolicyDef))]
[JsonSerializable(typeof(ProclamationDef))]
[JsonSerializable(typeof(PrologueDef))]
[JsonSerializable(typeof(QuarryDef))]
[JsonSerializable(typeof(QuestDef))]
[JsonSerializable(typeof(QuirkDef))]
[JsonSerializable(typeof(ReactionDef))]
[JsonSerializable(typeof(Region))]
[JsonSerializable(typeof(RelicTitleDef))]
[JsonSerializable(typeof(ReplyDef))]
[JsonSerializable(typeof(RevelDef))]
[JsonSerializable(typeof(RiteDef))]
[JsonSerializable(typeof(RumourDef))]
[JsonSerializable(typeof(RumourTwistDef))]
[JsonSerializable(typeof(SagaBeatDef))]
[JsonSerializable(typeof(SagaChainDef))]
[JsonSerializable(typeof(SagaEraDef))]
[JsonSerializable(typeof(Scenario))]
[JsonSerializable(typeof(SeatDef))]
[JsonSerializable(typeof(ShockDef))]
[JsonSerializable(typeof(SiteKindDef))]
[JsonSerializable(typeof(SkillDef))]
[JsonSerializable(typeof(SkillPathDef))]
[JsonSerializable(typeof(SpecialtyDef))]
[JsonSerializable(typeof(StoryDef))]
[JsonSerializable(typeof(StratagemDef))]
[JsonSerializable(typeof(StructureDef))]
[JsonSerializable(typeof(TalkDef))]
[JsonSerializable(typeof(TaxDef))]
[JsonSerializable(typeof(TenetDef))]
[JsonSerializable(typeof(TownStyleDef))]
[JsonSerializable(typeof(TraditionDef))]
[JsonSerializable(typeof(TreasureDef))]
[JsonSerializable(typeof(UnitType))]
[JsonSerializable(typeof(VentureDef))]
[JsonSerializable(typeof(VoiceDef))]
[JsonSerializable(typeof(WantedDef))]
[JsonSerializable(typeof(WareDef))]
[JsonSerializable(typeof(WildDef))]
[JsonSerializable(typeof(WorkshopDef))]
[JsonSerializable(typeof(WrestlerDef))]
internal sealed partial class PackJson : JsonSerializerContext
{
    // Source generation treats init-only properties as constructor parameters. For
    // an omitted field that would replace the pack's intended defaults (e.g. 60
    // days, an empty dictionary) with zero or null. Keep the actual parameterless
    // constructor and set only the supplied fields. The iOS linker roots both DTO
    // assemblies. Positional records and value types keep their generated readers.
    internal static void KeepDefaults(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || info.Type.IsValueType
            || info.Type.GetConstructor(Type.EmptyTypes) is not { } ctor) return;

        info.CreateObject = () => ctor.Invoke(null);
        var properties = info.Type.GetProperties().Where(p => p.SetMethod != null).ToDictionary(
            p => p.GetCustomAttributes(typeof(JsonPropertyNameAttribute), false)
                .OfType<JsonPropertyNameAttribute>().FirstOrDefault()?.Name ?? p.Name,
            StringComparer.OrdinalIgnoreCase);
        foreach (var field in info.Properties)
        {
            if (field.Set != null && properties.TryGetValue(field.Name, out var property))
                field.Set = property.SetValue;
        }
    }
}
