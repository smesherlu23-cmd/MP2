namespace MP.Engine.Tests;

public sealed class UnitDesignTests
{
    [Fact]
    public void KitReplacesActionButAddsProtectionAndUsesBestAirDefense()
    {
        var source = Duel();
        var model = Foot with { Protection = 3, AirDefense = 45 };
        var kit = new Gear("a", "small", 20, 7, 3, 5, 37, ObservationBonus: -8);
        var design = new UnitDesign(model, null).WithKit(kit);
        Assert.Equal((20, 7, 3, 8, 45, -8),
            (design.Chance, design.Power, design.Spread, design.Protection, design.AirDefense, design.Observation));
        Assert.Equal(57, design.Modify(kit with { AirDefense = 57 }).AirDefense);
        var original = design.WithKit(null);
        Assert.Equal((Foot.Chance, Foot.Power, Foot.Spread, 3, 45, 0),
            (original.Chance, original.Power, original.Spread, original.Protection, original.AirDefense, original.Observation));
        Assert.Null(original.Apply(source, 0).Rules.Models[0].Equipment);
        Assert.Same(original, original.Modify(original.Profile));
    }

    [Fact]
    public void EditingOneSharedKitPreservesTheOtherUsersAndRoundTrips()
    {
        var source = Example("village");
        var before = Files.Write(source);
        int index = Array.FindIndex(source.Rules.Models, m => m.Id == "Специалист");
        var original = UnitDesign.From(source.Rules, index);
        var change = original.Modify(original.Profile with { ObservationBonus = 9, Protection = 4 });
        var updated = change.Apply(source, index);
        Assert.Equal(before, Files.Write(source));
        Assert.Same(source.Groups, updated.Groups);
        Assert.Equal("Дозор", updated.Rules.Models.Single(m => m.Id == "Офицер").Equipment);
        Assert.Contains(original.Profile, updated.Rules.Catalogue!);
        var loaded = Files.Read<Scenario>(Files.Write(updated));
        var saved = UnitDesign.From(loaded.Rules, index);
        Assert.NotEqual(original.Model.Equipment, saved.Model.Equipment);
        Assert.Equal(change.Profile with { Id = saved.Model.Equipment! }, saved.Kit);
        Assert.Equal(Files.Write(updated), Files.Write(change.Apply(loaded, index)));
    }

    [Fact]
    public void EqualKitsRespectTheSelectedIdentifierEvenAfterUndoingAnEdit()
    {
        var source = Duel();
        var first = new Gear("first", "standard", 18, 3);
        var second = first with { Id = "second" };
        source = source with { Rules = source.Rules with { Catalogue = [first, second] } };
        var choice = UnitDesign.From(source.Rules, 0).WithKit(second);
        Assert.Equal("second", choice.Apply(source, 0).Rules.Models[0].Equipment);
        var edited = choice.Modify(second with { Chance = 29 });
        var reverted = edited.Modify(edited.Profile with { Chance = second.Chance });
        var result = reverted.Apply(source, 0);
        Assert.Equal("second", result.Rules.Models[0].Equipment);
        Assert.Same(source.Rules.Catalogue, result.Rules.Catalogue);
    }

    [Fact]
    public void CopyForOneGroupKeepsNumbersPersonalSettingsAndOtherTemplates()
    {
        var source = Duel(Access.Passage);
        var group = source.Groups[0] with { Units = [new("l", "foot", 2), new("x", "crew", 1)] };
        var kit = new Gear("personal", "personal", 22, 3);
        source = source with
        {
            Rules = source.Rules with { Catalogue = [kit] },
            Groups = [group, source.Groups[1]],
            Overrides = [new("l-0001", "Вера", 2, 7, Equipment: kit.Id)]
        };
        var original = UnitDesign.From(source.Rules, 0);
        var edited = original.Modify(original.Profile with { Protection = 3 });
        var onlyTemplate = edited.Apply(source, 0, "новый");
        Assert.Same(source.Groups, onlyTemplate.Groups);
        var result = edited.Apply(source, 0, " новый ", "left");
        Assert.Equal("новый", result.Rules.Models[^1].Id);
        Assert.Same(Foot, result.Rules.Models[0]);
        Assert.Same(group.Units[1], result.Groups[0].Units[1]);
        Assert.Same(source.Groups[1], result.Groups[1]);
        Assert.Same(source.Overrides, result.Overrides);
        var report = Simulate(result);
        Assert.Equal(Simulate(source).Units.Select(u => u.Id), report.Units.Select(u => u.Id));
        var person = report.Unit("l-0001");
        Assert.Equal(("новый", "Вера", 2, 7, kit.Id),
            (person.Model, person.Name, person.Ammo, person.Training, person.Equipment));
        Assert.Equal(result.Rules.Models[^1].Equipment, report.Unit("l-0002").Equipment);
        Assert.Equal("foot", report.Unit("r-0001").Model);
    }

    [Fact]
    public void ReassigningVehiclePreservesCrewNumbers()
    {
        var source = Duel(Access.Passage);
        source = source with
        {
            Groups = [source.Groups[0] with { Units = [new("v", "car", 1)] }, source.Groups[1]],
            Overrides = [new("v-0001/c2", "Алексей")]
        };
        var design = UnitDesign.From(source.Rules, 1);
        var result = design.Apply(source, 1, "car variant", "left");
        var report = Simulate(result);
        Assert.Equal("car variant", report.Unit("v-0001").Model);
        Assert.Equal("v-0001", report.Unit("v-0001/c1").Vehicle);
        Assert.Equal("Алексей", report.Unit("v-0001/c2").Name);
    }

    [Fact]
    public void GeneratedIdentifiersDoNotBindUnrelatedFreeTextEquipment()
    {
        var source = Duel();
        source = source with
        {
            Rules = source.Rules with { Models = [Foot, Car with { Equipment = "foot · комплект" }, source.Rules.Models[2]] },
            Overrides = [new("r-0001", Equipment: "foot · комплект 2")]
        };
        var design = UnitDesign.From(source.Rules, 0);
        var result = design.Modify(design.Profile with { Chance = 80 }).Apply(source, 0);
        Assert.Equal("foot · комплект 3", Assert.Single(result.Rules.Catalogue!).Id);
        Assert.Equal("foot · комплект 3", result.Rules.Models[0].Equipment);
    }

    [Fact]
    public void RejectsWrongSelectionNamesAssignmentsAndInvalidModulesWithoutMutatingSource()
    {
        var source = Duel();
        var before = Files.Write(source);
        var design = UnitDesign.From(source.Rules, 0);
        Assert.Throws<ArgumentException>(() => design.Apply(source, 2));
        Assert.Throws<ArgumentException>(() => design.Apply(source, 0, "  "));
        Assert.Throws<ArgumentException>(() => design.Apply(source, 0, " crew "));
        Assert.Throws<ArgumentException>(() => design.Apply(source, 0, assignGroup: "left"));
        Assert.Throws<ArgumentException>(() => design.Apply(source, 0, "new", "unknown"));
        Assert.Throws<ArgumentException>(() => UnitDesign.From(source.Rules, 1).Apply(source, 1, "new", "left"));
        Assert.Throws<ArgumentException>(() => design.Modify(design.Profile with { Chance = 101 }).Apply(source, 0));
        Assert.Equal(before, Files.Write(source));
    }
}
