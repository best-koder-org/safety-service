using Microsoft.EntityFrameworkCore;
using SafetyService.Data;

namespace SafetyService.Tests.TestHelpers;

public static class TestDatabaseHelper
{
    public static SafetyDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<SafetyDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var context = new SafetyDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }
}
