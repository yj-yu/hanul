using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Shared.Faces;

/// <summary>Reads what a portrait needs off a campaign person: genome, culture palette, age, post, scars and blood.</summary>
public static class FaceSubjects
{
    /// <summary>A complete gallery selection stores both copies of every feature with
    /// chosen dominance. This survives save/load and a change in post or army.</summary>
    public static bool UsesGallery(Looks looks)
    {
        ArgumentNullException.ThrowIfNull(looks);
        for (int i = 0; i < Looks.GeneCount; i++)
        {
            byte selected = looks.Allele((LookGene)i, 0);
            if (Looks.Dominance(selected) != Looks.ChosenDominance || selected != looks.Allele((LookGene)i, 1))
                return false;
        }
        return true;
    }

    /// <summary>Pick a bank frame with the same appearance used in the editor.
    /// A later birthday, post or illness can affect the living overlay but must not
    /// change the underlying painting to a different person.</summary>
    public static FaceChoice PortraitChoice(FaceBook book, FaceSubject subject, int initialAge)
    {
        ArgumentNullException.ThrowIfNull(subject);
        bool handPicked = UsesGallery(subject.Looks);
        if (handPicked || subject.Age != initialAge)
        {
            subject = subject with
            {
                Age = initialAge,
                Blood = handPicked ? Array.Empty<string>() : subject.Blood,
            };
        }
        return FaceComposer.Choose(book, subject);
    }

    public static FaceSubject Of(CampaignWorld world, Character person)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(person);
        Culture culture = world.Content.GetCulture(person.Culture);
        int day = person.IsAlive ? world.Day : person.DeathDay;
        var blood = new List<string>();
        foreach (int trait in world.ShownBlood(person))
        {
            blood.Add(world.BloodTraitDefs[trait].Id.Name);
        }

        return new FaceSubject
        {
            Looks = person.Looks,
            Culture = person.Culture.Value,
            Palette = PaletteOf(culture),
            Male = person.Sex == Sex.Male,
            Age = person.AgeAt(day, world.DaysPerYear),
            Ruler = person.Post == CharacterPost.Ruler,
            Armoured = person.Post is CharacterPost.General or CharacterPost.Captain or CharacterPost.Chief,
            Plain = person.Post is CharacterPost.Drifter or CharacterPost.Prisoner,
            LostEye = person.Has(Scar.LostEye),
            FaceScar = person.Has(Scar.FaceScar),
            Blood = blood,
        };
    }

    public static string[] PaletteOf(Culture culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return new[] { culture.Palette.Base, culture.Palette.Accent1, culture.Palette.Accent2, culture.Palette.Dark, culture.Palette.Light };
    }
}
