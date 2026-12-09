
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Military.Organization;

public class MilitaryHierarchyTests
{
    private static Division CreateDivision(string name = "Division A")
    {
        return new Division(
            name: name,
            position: new Province(1, "Test Province"),
            fuel: 100,
            ammunition: 100
        );
    }

    [Fact]
    public void Division_CanContainBattalionsWithCompanies()
    {
        var division = CreateDivision();

        var battalion = new Battalion(
            1, "I Battalion", BattalionType.Infantry);

        var companyA = new Company(
            1, "Company A", CompanyType.Infantry);

        var companyB = new Company(
            2, "Company B", CompanyType.HeavyWeapons);

        battalion.AddCompany(companyA);
        battalion.AddCompany(companyB);

        division.AddBattalion(battalion);

        Assert.Single(division.Battalions);
        Assert.Equal(2, battalion.Companies.Count);

        Assert.Same(division, battalion.ParentDivision);
        Assert.Same(battalion, companyA.ParentBattalion);
        Assert.Same(battalion, companyB.ParentBattalion);
    }

    [Fact]
    public void Company_CannotBelongToTwoBattalions()
    {
        var first = new Battalion(
            1, "First", BattalionType.Infantry);

        var second = new Battalion(
            2, "Second", BattalionType.Infantry);

        var company = new Company(
            1, "Company A", CompanyType.Infantry);

        first.AddCompany(company);

        Assert.Throws<InvalidOperationException>(
            () => second.AddCompany(company));

        Assert.Empty(second.Companies);
        Assert.Same(first, company.ParentBattalion);
    }

    [Fact]
    public void Battalion_CannotBelongToTwoDivisions()
    {
        var first = CreateDivision("First Division");
        var second = CreateDivision("Second Division");

        var battalion = new Battalion(
            1, "I Battalion", BattalionType.Infantry);

        first.AddBattalion(battalion);

        Assert.Throws<InvalidOperationException>(
            () => second.AddBattalion(battalion));

        Assert.Empty(second.Battalions);
        Assert.Same(first, battalion.ParentDivision);
    }

    [Fact]
    public void DuplicateIdentifiersWithinParent_AreRejected()
    {
        var division = CreateDivision();

        division.AddBattalion(new Battalion(
            1, "First", BattalionType.Infantry));

        Assert.Throws<InvalidOperationException>(
            () => division.AddBattalion(new Battalion(
                1, "Duplicate", BattalionType.Artillery)));

        var battalion = new Battalion(
            2, "Second", BattalionType.Infantry);

        battalion.AddCompany(new Company(
            1, "A", CompanyType.Infantry));

        Assert.Throws<InvalidOperationException>(
            () => battalion.AddCompany(new Company(
                1, "B", CompanyType.Infantry)));
    }

    [Fact]
    public void AddingHierarchy_DoesNotChangeExistingDivisionResources()
    {
        var division = CreateDivision();

        int initialManpower =
            division.Composition.Manpower.Current;

        var battalion = new Battalion(
            1, "I Battalion", BattalionType.Infantry);

        battalion.AddCompany(new Company(
            1, "A", CompanyType.Infantry));

        division.AddBattalion(battalion);

        Assert.Equal(
            initialManpower,
            division.Composition.Manpower.Current);
    }
   private static Battalion CreateBattalion(int id) =>
        new Battalion(id, $"Battalion {id}", BattalionType.Infantry);

    [Theory]
    [InlineData(0, "Infantry Regiment", typeof(ArgumentOutOfRangeException))]
    [InlineData(1, " ", typeof(ArgumentException))]
    public void RegimentRequiresPositiveIdAndNonblankName(int id, string name, Type expected)
    {
        Assert.Throws(expected, () => { _ = new Regiment(id, name); });
    }

    [Fact]
    public void DivisionProjectsThreeRegimentalBattalionsInAdditionOrder()
    {
        var division = CreateDivision();
        var battalionView = division.Battalions;
        var regimentView = division.Regiments;
        var directBefore = CreateBattalion(8);
        var directAfter = CreateBattalion(4);
        var third = CreateBattalion(3);
        var first = CreateBattalion(1);
        var second = CreateBattalion(2);
        var company = new Company(1, "A", CompanyType.Infantry);
        first.AddCompany(company);

        // Le régiment de référence américain de 1944 compte trois bataillons.
        // L'ordre choisi pour ce test permet de repérer un tri accidentel.
        var regiment = new Regiment(1, "Infantry Regiment");
        regiment.AddBattalion(third);
        regiment.AddBattalion(first);
        regiment.AddBattalion(second);
        Assert.Null(regiment.ParentDivision);
        Assert.Same(regiment, first.ParentRegiment);
        Assert.Null(first.ParentDivision);

        division.AddBattalion(directBefore);
        division.AddRegiment(regiment);
        division.AddBattalion(directAfter);

        Assert.False(regimentView is IList<Regiment> { IsReadOnly: false });
        Assert.False(regiment.Battalions is IList<Battalion> { IsReadOnly: false });
        Assert.Same(regiment, Assert.Single(regimentView));
        Assert.Same(division, regiment.ParentDivision);
        Assert.Collection(regiment.Battalions,
            battalion => Assert.Same(third, battalion),
            battalion => Assert.Same(first, battalion),
            battalion => Assert.Same(second, battalion));
        Assert.Collection(battalionView,
            battalion => Assert.Same(directBefore, battalion),
            battalion => Assert.Same(third, battalion),
            battalion => Assert.Same(first, battalion),
            battalion => Assert.Same(second, battalion),
            battalion => Assert.Same(directAfter, battalion));
        Assert.All(regiment.Battalions, battalion =>
        {
            Assert.Same(regiment, battalion.ParentRegiment);
            Assert.Same(division, battalion.ParentDivision);
        });
        Assert.Null(directBefore.ParentRegiment);
        Assert.Same(division, directBefore.ParentDivision);
        Assert.Same(first, company.ParentBattalion);
    }

    [Fact]
    public void PhysicalParentsAreExclusiveEvenBeforeDivisionAttachment()
    {
        var firstDivision = CreateDivision("First");
        var secondDivision = CreateDivision("Second");
        var firstRegiment = new Regiment(1, "First");
        var secondRegiment = new Regiment(2, "Second");
        var nested = CreateBattalion(1);
        var direct = CreateBattalion(2);
        firstRegiment.AddBattalion(nested);
        firstDivision.AddBattalion(direct);

        Assert.Throws<InvalidOperationException>(() => secondRegiment.AddBattalion(nested));
        Assert.Throws<InvalidOperationException>(() => firstDivision.AddBattalion(nested));
        Assert.Throws<InvalidOperationException>(() => secondRegiment.AddBattalion(direct));
        Assert.Empty(secondRegiment.Battalions);
        Assert.Same(direct, Assert.Single(firstDivision.Battalions));
        Assert.Same(firstRegiment, nested.ParentRegiment);
        Assert.Null(nested.ParentDivision);
        Assert.Null(direct.ParentRegiment);

        firstDivision.AddRegiment(firstRegiment);
        Assert.Throws<InvalidOperationException>(() => secondDivision.AddRegiment(firstRegiment));
        Assert.Same(firstDivision, firstRegiment.ParentDivision);
        Assert.Same(firstDivision, nested.ParentDivision);
        Assert.Empty(secondDivision.Regiments);
        Assert.Empty(secondDivision.Battalions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegimentAttachmentValidatesAllBattalionIdsBeforeMutation(bool existingIsRegimental)
    {
        var division = CreateDivision();
        var existing = CreateBattalion(1);
        if (existingIsRegimental)
        {
            var owner = new Regiment(1, "Existing");
            owner.AddBattalion(existing);
            division.AddRegiment(owner);
        }
        else
        {
            division.AddBattalion(existing);
        }

        // L'identifiant en conflit arrive après un bataillon admissible.
        var initialRegiments = division.Regiments.ToArray();
        var candidate = new Regiment(2, "Candidate");
        var first = CreateBattalion(2);
        var collision = CreateBattalion(1);
        candidate.AddBattalion(first);
        candidate.AddBattalion(collision);

        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(candidate));
        Assert.Equal(initialRegiments, division.Regiments.ToArray());
        Assert.Same(existing, Assert.Single(division.Battalions));
        Assert.Null(candidate.ParentDivision);
        Assert.All(candidate.Battalions, battalion =>
        {
            Assert.Same(candidate, battalion.ParentRegiment);
            Assert.Null(battalion.ParentDivision);
        });

        var addedAfterFailure = CreateBattalion(3);
        candidate.AddBattalion(addedAfterFailure);
        var other = CreateDivision("Other");
        other.AddRegiment(candidate);
        Assert.Same(other, collision.ParentDivision);
        Assert.Same(other, first.ParentDivision);
        Assert.Same(other, addedAfterFailure.ParentDivision);
    }

    [Fact]
    public void BattalionIdsAreUniqueWithinRegimentAndAcrossDivision()
    {
        var division = CreateDivision();
        var regiment = new Regiment(1, "Infantry Regiment");
        var existing = CreateBattalion(1);
        var duplicate = CreateBattalion(1);
        regiment.AddBattalion(existing);

        Assert.Throws<InvalidOperationException>(() => regiment.AddBattalion(duplicate));
        Assert.Same(existing, Assert.Single(regiment.Battalions));
        Assert.Null(duplicate.ParentRegiment);

        division.AddRegiment(regiment);
        Assert.Throws<InvalidOperationException>(() => division.AddBattalion(duplicate));
        Assert.Same(existing, Assert.Single(division.Battalions));
        Assert.Null(duplicate.ParentDivision);
    }

    [Fact]
    public void RegimentIdsAreUniqueWithinEachDivision()
    {
        var division = CreateDivision();
        var other = CreateDivision("Other");
        var existing = new Regiment(1, "Existing");
        var candidate = new Regiment(1, "Candidate");
        existing.AddBattalion(CreateBattalion(1));
        candidate.AddBattalion(CreateBattalion(2));
        division.AddRegiment(existing);

        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(candidate));
        Assert.Same(existing, Assert.Single(division.Regiments));
        Assert.Single(division.Battalions);
        Assert.Null(candidate.ParentDivision);

        other.AddRegiment(candidate);
        Assert.Same(candidate, Assert.Single(other.Regiments));
        Assert.Same(other, candidate.ParentDivision);
    }

    [Fact]
    public void EmptyRegimentMustBeAssembledBeforeAttachment()
    {
        var division = CreateDivision();
        var regiment = new Regiment(1, "Infantry Regiment");

        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(regiment));
        Assert.Empty(division.Regiments);
        Assert.Empty(division.Battalions);
        Assert.Null(regiment.ParentDivision);

        regiment.AddBattalion(CreateBattalion(1));
        division.AddRegiment(regiment);
        Assert.Same(division, regiment.ParentDivision);
    }

    [Fact]
    public void AttachedRegimentCannotGainBattalionsInLegacyMode()
    {
        var division = CreateDivision();
        var regiment = new Regiment(1, "Infantry Regiment");
        var existing = CreateBattalion(1);
        var late = CreateBattalion(2);
        regiment.AddBattalion(existing);
        division.AddRegiment(regiment);

        Assert.Equal(DivisionResourceMode.Legacy, division.ResourceMode);
        Assert.Throws<InvalidOperationException>(() => regiment.AddBattalion(late));
        Assert.Same(existing, Assert.Single(regiment.Battalions));
        Assert.Same(existing, Assert.Single(division.Battalions));
        Assert.Null(late.ParentRegiment);
        Assert.Null(late.ParentDivision);
    }

    [Fact]
    public void RegimentalBattalionsShareDivisionResourceAndLossAccounting()
    {
        var division = new Division("Division", new Province(1, "Test Province"),
            fuel: 100, ammunition: 100,
            composition: new DivisionComposition(manpower: 40, infantryEquipment: 0, artillery: 0, tanks: 0));
        var regiment = new Regiment(1, "Infantry Regiment");
        var third = CreateBattalion(3);
        var first = CreateBattalion(1);
        var second = CreateBattalion(2);
        var direct = CreateBattalion(4);
        foreach (var battalion in new[] { third, first, second, direct })
        {
            battalion.AddCompany(new Company(1, "A", CompanyType.Infantry,
                new CompanyComposition(manpower: 10)));
        }
        regiment.AddBattalion(third);
        regiment.AddBattalion(first);
        regiment.AddBattalion(second);

        var legacy = division.GetCurrentResourceTotals();
        division.AddRegiment(regiment);
        Assert.Equal(legacy, division.GetCurrentResourceTotals());
        Assert.Equal(30, division.GetHierarchicalResourceTotals().Personnel.Available);
        division.AddBattalion(direct);
        division.EnableHierarchicalResources();
        Assert.Equal(legacy, division.GetCurrentResourceTotals());

        division.ApplyPersonnelCasualties(new PersonnelCasualtyReport(5, 0, 0));

        // Le test utilise quatre pools égaux. Le départage existant suit les identifiants.
        Assert.Equal(8, first.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(9, second.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(9, third.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(9, direct.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(legacy, FormationResourceTotals.Capture(division.Composition));
        var personnel = division.GetCurrentResourceTotals().Personnel;
        Assert.Equal(40, personnel.Authorized);
        Assert.Equal(35, personnel.Available);
        Assert.Equal(5, personnel.KilledInAction);
    }

    [Fact]
    public void HierarchicalActivationProtectsRegimentsAndTheirBattalions()
    {
        var division = new Division("Division", new Province(1, "Test Province"),
            fuel: 100, ammunition: 100,
            composition: new DivisionComposition(manpower: 1, infantryEquipment: 0, artillery: 0, tanks: 0));
        var regiment = new Regiment(1, "Existing");
        var battalion = CreateBattalion(1);
        battalion.AddCompany(new Company(1, "A", CompanyType.Infantry, new CompanyComposition(manpower: 1)));
        regiment.AddBattalion(battalion);
        division.AddRegiment(regiment);
        division.EnableHierarchicalResources();

        var extra = new Regiment(2, "Late");
        var extraBattalion = CreateBattalion(2);
        extra.AddBattalion(extraBattalion);
        var extraCompany = new Company(2, "B", CompanyType.Infantry, new CompanyComposition(manpower: 1));
        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(extra));
        Assert.Throws<InvalidOperationException>(() => battalion.AddCompany(extraCompany));
        Assert.Same(regiment, Assert.Single(division.Regiments));
        Assert.Same(battalion, Assert.Single(division.Battalions));
        Assert.Single(battalion.Companies);
        Assert.Null(extra.ParentDivision);
        Assert.Null(extraBattalion.ParentDivision);
        Assert.Null(extraCompany.ParentBattalion);
    }


    [Fact]
    public void LargeHierarchy_CanBeConstructed()
    {
        var divisions = new List<Division>();

        for (int d = 0; d < 100; d++)
        {
            var division = CreateDivision($"Division {d}");

            for (int b = 1; b <= 12; b++)
            {
                var battalion = new Battalion(
                    b,
                    $"Battalion {b}",
                    BattalionType.Infantry);

                for (int c = 1; c <= 4; c++)
                {
                    battalion.AddCompany(new Company(
                        c,
                        $"Company {c}",
                        CompanyType.Infantry));
                }

                division.AddBattalion(battalion);
            }

            divisions.Add(division);
        }

        Assert.Equal(100, divisions.Count);

        Assert.Equal(
            1200,
            divisions.Sum(d => d.Battalions.Count));

        Assert.Equal(
            4800,
            divisions.Sum(d =>
                d.Battalions.Sum(b => b.Companies.Count)));
    }
}
