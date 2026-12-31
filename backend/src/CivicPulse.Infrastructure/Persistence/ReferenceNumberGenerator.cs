using System.Data;
using System.Data.Common;
using System.Globalization;
using CivicPulse.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CivicPulse.Infrastructure.Persistence;

/// <summary>
/// Hands out sequential reference numbers (CP-YYYY-NNNNNN) using a per-year counter row and an atomic
/// <c>UPDATE ... RETURNING</c> statement. The SQL works on both PostgreSQL and SQLite (used by integration tests).
/// </summary>
public sealed class ReferenceNumberGenerator(AppDbContext db) : IReferenceNumberGenerator
{
    public async Task<string> NextAsync(int year, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var transaction = db.Database.CurrentTransaction?.GetDbTransaction();

            // Create the counter row on first use of a year. ON CONFLICT DO NOTHING makes this race-free on both
            // PostgreSQL and SQLite and, unlike an insert through the change tracker, never touches pending entities.
            await using (var create = connection.CreateCommand())
            {
                create.Transaction = transaction;
                create.CommandText =
                    "INSERT INTO \"IssueReferenceCounters\" (\"Year\", \"LastValue\") VALUES (@year, 0) ON CONFLICT (\"Year\") DO NOTHING";
                AddYearParameter(create, year);
                await create.ExecuteNonQueryAsync(cancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                "UPDATE \"IssueReferenceCounters\" SET \"LastValue\" = \"LastValue\" + 1 WHERE \"Year\" = @year RETURNING \"LastValue\"";
            AddYearParameter(command, year);

            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result is null or DBNull)
            {
                throw new InvalidOperationException($"Reference counter for year {year} could not be incremented.");
            }

            var sequence = Convert.ToInt32(result, CultureInfo.InvariantCulture);
            return $"CP-{year}-{sequence:D6}";
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static void AddYearParameter(DbCommand command, int year)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@year";
        parameter.Value = year;
        command.Parameters.Add(parameter);
    }
}
