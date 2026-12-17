using Microsoft.EntityFrameworkCore;
using FinalProject.Tests.Support;

namespace FinalProject.Tests.Support;

[TestFixture]
public sealed class SqliteTestDatabaseTests
{
    [Test]
    public async Task CreateAsync_CreatesSchemaAndSupportsTransactions()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();

        await using var transaction =
            await context.Database.BeginTransactionAsync();

        Assert.That(context.Database.IsRelational(), Is.True);
        Assert.That(transaction, Is.Not.Null);
    }
}
