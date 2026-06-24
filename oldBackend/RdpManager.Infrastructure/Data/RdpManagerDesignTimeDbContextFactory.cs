using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RdpManager.Infrastructure.Data;

public sealed class RdpManagerDesignTimeDbContextFactory : IDesignTimeDbContextFactory<RdpManagerDbContext>
{
    public RdpManagerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<RdpManagerDbContext>()
            .UseSqlite("Data Source=rdp-manager.dev.db")
            .Options;

        return new RdpManagerDbContext(options);
    }
}
