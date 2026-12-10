namespace ReportRelay;

public sealed class OcrJobs(IHostApplicationLifetime lifetime, ILogger<OcrJobs> logger)
{
    private sealed record Job(string Workspace, DateTimeOffset Started, TaskCompletionSource<IResult> Result);

    private readonly object gate = new();
    private readonly Dictionary<Guid, Job> jobs = [];
    private const int MaxActiveJobs = 2;
    private const int MaxTrackedJobs = 50;

    public IResult Start(string workspace, Func<CancellationToken, Task<IResult>> run)
    {
        var id = Guid.NewGuid();
        var job = new Job(workspace, DateTimeOffset.UtcNow, new(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (gate)
        {
            Prune();
            var active = jobs.Values.Where(item => !item.Result.Task.IsCompleted);
            if (active.Any(item => item.Workspace == workspace) || active.Count() >= MaxActiveJobs)
                return Results.Problem("OCR is busy. Wait for the current extraction and try again.", statusCode: 429);
            jobs.Add(id, job);
        }

        _ = Task.Run(async () =>
        {
            try
            {
                job.Result.SetResult(await run(lifetime.ApplicationStopping));
            }
            catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
            {
                job.Result.SetResult(Results.Problem("The service restarted. Check the inbox before retrying.", statusCode: 503));
            }
            catch (Exception exception)
            {
                logger.LogError("Background OCR job {JobId} failed with {ErrorType}.", id, exception.GetType().Name);
                job.Result.SetResult(Results.Problem("Image processing failed. Try again shortly.", statusCode: 503));
            }
        });
        return Pending(id);
    }

    public IResult Get(string workspace, Guid id)
    {
        lock (gate)
        {
            if (!jobs.TryGetValue(id, out var job) || job.Workspace != workspace)
                return Results.Problem("The OCR job is unavailable. Check the inbox before retrying.", statusCode: 404);
            return job.Result.Task.IsCompletedSuccessfully ? job.Result.Task.Result : Pending(id);
        }
    }

    public IResult ClearWorkspace(string workspace, Action clear)
    {
        lock (gate)
        {
            var existing = jobs.Where(entry => entry.Value.Workspace == workspace).ToArray();
            if (existing.Any(entry => !entry.Value.Result.Task.IsCompleted))
                return Results.Problem("Wait for image processing to finish before resetting.", statusCode: 409);
            clear();
            foreach (var entry in existing) jobs.Remove(entry.Key);
            return Results.NoContent();
        }
    }

    private void Prune()
    {
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-5);
        foreach (var entry in jobs.Where(entry => entry.Value.Result.Task.IsCompleted).OrderBy(entry => entry.Value.Started).ToArray())
        {
            if (entry.Value.Started >= cutoff && jobs.Count < MaxTrackedJobs) break;
            jobs.Remove(entry.Key);
        }
    }

    private static IResult Pending(Guid id) => Results.Accepted($"/api/ocr/{id}", new { jobId = id });
}
