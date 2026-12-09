namespace WoF.Simulation.Military.Organization;

public sealed class Regiment
{
    private readonly List<Battalion> _battalions = new();

    public int Id { get; }
    public string Name { get; }
    public Division? ParentDivision { get; private set; }
    public IReadOnlyList<Battalion> Battalions { get; }

    public Regiment(int id, string name)
    {
        if (id <= 0)
            throw new ArgumentOutOfRangeException(nameof(id));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Regiment name cannot be empty.", nameof(name));

        Id = id;
        Name = name;
        Battalions = _battalions.AsReadOnly();
    }

    public void AddBattalion(Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);

        // Le rattachement fixe l'ordre et la composition du régiment.
        if (ParentDivision is not null)
            throw new InvalidOperationException("Cannot add battalions to an attached regiment.");

        if (_battalions.Any(existing => existing.Id == battalion.Id))
            throw new InvalidOperationException("Battalion ID already exists in this regiment.");

        battalion.AttachTo(this);
        _battalions.Add(battalion);
    }

    // Division.AddRegiment valide tout le lot avant cet appel.
    internal void AttachTo(Division division) => ParentDivision = division;
}