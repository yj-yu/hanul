using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const uint HearthTag = 0x31545248; // HRT1

    // Offers are reconstructed from an existing flight. No journey, no extension.
    private SimWriter? HearthBlock()
    {
        if (_firesides.Count == 0)
            return null;
        var buffer = new SimWriter();
        foreach (var story in _firesides)
        {
            var h = story.Trip;
            void Put(int value) => buffer.WriteInt32(value);
            Put(h.Battle);
            Put(h.Hero);
            Put(h.Guest);
            Put(h.Army);
            Put(h.Home);
            Put(h.From);
            Put((int)h.Stage);
            Put(h.Started);
            Put(h.Changed);
            Put(h.Until);
            Put(h.Food);
            Put(h.Protected ? 1 : 0);
            Put(h.Before);
            Put(h.After);
            Put(h.Lost);
            Put(h.Returned);
            Put(h.Levy);
            Put(h.Stored);
            Put(h.Invited);
            Put(h.Household);
            if (story.Away is not { } person)
                continue;
            buffer.WriteString(person.Given);
            buffer.WriteString(person.Family);
            Put((int)person.Sex);
            Put(person.Born);
            Put(person.Brawn);
            Put(person.Craft);
            Put(person.Wits);
            Put(person.Gifted ? 1 : 0);
            Put(person.Practice);
        }
        return buffer;
    }

    private void LoadHearths(SimReader reader)
    {
        _firesides.Clear();
        if (!reader.TryReadTag(HearthTag))
            return;
        var data = new SimReader(reader.ReadBytes());
        var battles = new HashSet<int>();
        var active = new HashSet<int>();
        int Get() => data.ReadInt32();
        bool Flag() => Get() switch { 0 => false, 1 => true, _ => throw new InvalidDataException("Invalid hearth flag.") };
        if (data.EndOfData)
            throw new InvalidDataException("Empty homeward journey.");
        while (!data.EndOfData)
        {
            var h = new HearthJourney(Get(), Get(), Get(), Get(), Get(), Get(), (HearthStage)Get(),
                Get(), Get(), Get(), Get(), Flag(), Get(), Get(), Get(), Get(), Get(), Get(), Get(), Get());
            if ((uint)h.Battle >= _nextBattleId || !battles.Add(h.Battle) || !Enum.IsDefined(h.Stage)
                || h.Stage == HearthStage.Offered || CharacterById(h.Hero) is null || CharacterById(h.Guest) is null
                || h.Hero == h.Guest || ArmyById(h.Army) is null || (uint)h.Home >= _regions.Length
                || (uint)h.From >= _regions.Length || h.Home == h.From || !IsLinked(h.Home, h.From)
                || h.Started < 0 || h.Changed < h.Started || h.Changed > Tick
                || (h.Stage == HearthStage.Supper ? h.Until <= Tick || h.Until - h.Changed != SupperHours * TicksPerHour : h.Until != 0)
                || h.Food is < 0 or > 2 || h.Before is < 0 or > MaxManorPeople || h.After is < 0 or > MaxManorPeople
                || h.Lost < 0 || h.Levy < 0 || h.Stored < 0 || h.Returned is < 0 or > 1
                || h.Invited < -1 || h.Household < -1 || (h.Invited >= 0) != (h.Lost > 0)
                || (h.Household >= 0) != (h.Returned == 1) || h.Returned > h.Lost
                || (h.Stage != HearthStage.Lit && (h.Stored > 0 || h.Returned != 0))
                || (h.Protected && h.Lost != 0)
                || (h.Stage is HearthStage.Road or HearthStage.Gate or HearthStage.Levy && h.Food != 0)
                || (h.Stage == HearthStage.Guarding && h.Food != 1)
                || (h.Stage == HearthStage.Home && h.Food > 1)
                || (h.Stage == HearthStage.Road && h.After != 0)
                || (h.Stage is HearthStage.Gate or HearthStage.Levy or HearthStage.Guarding && h.After != h.Before)
                || (h.Stage is HearthStage.Home or HearthStage.Supper or HearthStage.Lit && h.Lost > 0 && h.Lost != h.Before / 4)
                || (h.Household >= 0 && h.Household <= h.Invited)
                || (h.Stored > MaxManorPeople)
                || (h.Stage is HearthStage.Lit or HearthStage.Supper && h.Food < 1)
                || (h.Stage is HearthStage.Road or HearthStage.Gate or HearthStage.Guarding or HearthStage.Levy
                    && (h.Lost != 0 || h.Levy != 0 || h.Protected))
                || (h.Stage is HearthStage.Home or HearthStage.Supper or HearthStage.Lit && h.Before - h.After != h.Lost)
                || (!h.Ended && !active.Add(h.Hero)))
                throw new InvalidDataException("Invalid homeward journey.");

            if (Tick - h.Started < PassMemoryTicks && !_passCommands.Exists(p => p.Battle == h.Battle))
                throw new InvalidDataException("Missing record of recent flight.");
            foreach (var p in _passCommands)
                if (p.Battle == h.Battle && (p.Commander != h.Hero || p.Exile != h.Guest || p.Region != h.Home
                    || p.Shelter != h.From || p.Loser != h.Army || p.Started != h.Started))
                    throw new InvalidDataException("Journey does not match the recorded flight.");

            Neighbour? neighbour = null;
            if (h.Invited >= 0)
            {
                neighbour = new Neighbour(h.Invited, data.ReadString(512), data.ReadString(512), (Sex)Get(),
                    Get(), Get(), Get(), Get(), Flag(), Get());
                if (!Enum.IsDefined(neighbour.Sex) || neighbour.Born > Day || neighbour.Practice < 0
                    || neighbour.Brawn is < 1 or > Commoner.MaxTalent || neighbour.Craft is < 1 or > Commoner.MaxTalent
                    || neighbour.Wits is < 1 or > Commoner.MaxTalent)
                    throw new InvalidDataException("Invalid displaced household.");
            }
            _firesides.Add(new Fireside(h, neighbour));
        }
    }
}
