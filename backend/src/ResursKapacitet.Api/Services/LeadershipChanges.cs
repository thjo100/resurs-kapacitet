namespace ResursKapacitet.Api.Services;

/// <summary>
/// Realtid för ledningsgruppen (v1.45.1). Varje lyckad skrivning under /api/leadership höjer en räknare, och
/// GET /api/leadership/events säger till dem som har sidan öppen. Signalen bär aldrig något innehåll: var och en
/// hämtar sedan det den själv får se, så att behörigheterna är desamma som för resten av API:et.
/// </summary>
public static class LeadershipChanges
{
    private static readonly object Lock = new();
    private static long version;
    private static TaskCompletionSource next = New();

    private static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static long Version => Interlocked.Read(ref version);

    public static void Bump()
    {
        TaskCompletionSource done;
        lock (Lock)
        {
            version++;
            done = next;
            next = New();
        }
        done.TrySetResult();
    }

    /// <summary>Väntar tills något ändrats efter <paramref name="seen"/>, eller tills tiden gått. Sant om något ändrats.</summary>
    public static async Task<bool> WaitAsync(long seen, TimeSpan timeout, CancellationToken ct)
    {
        Task wait;
        lock (Lock)
        {
            if (version != seen) return true;
            wait = next.Task;
        }
        try
        {
            await wait.WaitAsync(timeout, ct);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
