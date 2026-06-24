namespace RdpManager.Core.Entities;

public sealed class ConnectionGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public Guid? ParentGroupId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ConnectionGroup? ParentGroup { get; set; }
    public List<ConnectionGroup> ChildGroups { get; set; } = [];
    public List<Connection> Connections { get; set; } = [];
}
