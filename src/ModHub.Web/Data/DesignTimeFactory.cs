using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ModHub.Web.Data;

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<ModHubDbContext>
{
    public ModHubDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ModHubDbContext>().UseSqlite("Data Source=design.db").Options);
}
