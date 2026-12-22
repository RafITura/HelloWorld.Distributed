using Npgsql;

namespace HelloWorld.ServiceDefaults;

public static class DatabaseFailures
{
    /// <summary>
    /// Whether a consumer should wait and retry. Only errors about the data itself count against an
    /// event. Everything else, including a missing table or a wrong password, is the environment's
    /// fault, and dead-lettering healthy events because of it would lose them.
    /// </summary>
    public static bool ShouldRetry(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is NpgsqlException)
            {
                // Class 22 is invalid data, such as text that is too long. Class 23 is a broken constraint.
                return current is not PostgresException { SqlState: ['2', '2' or '3', ..] };
            }
        }

        return false;
    }

    /// <summary>Whether a request failed only because the database is unreachable, restarting or overloaded.</summary>
    public static bool IsOutage(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is NpgsqlException { IsTransient: true } or PostgresException { SqlState: ['5', '7', 'P', ..] })
            {
                return true;
            }
        }

        return false;
    }
}
