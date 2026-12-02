using CouchPad.Core.Automation;

namespace CouchPad.Platform.Windows;

/// <summary>Runs a display change with mandatory rollback after an attempted mutation.</summary>
public static class DisplayTransaction
{
    public static async Task ExecuteAsync(
        Func<Task> validate, Func<Task> apply, Func<Task> verify, Func<Task> rollback,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validate);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(verify);
        ArgumentNullException.ThrowIfNull(rollback);
        cancellationToken.ThrowIfCancellationRequested();
        await validate().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await apply().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await verify().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (RescueDecisionUncertainException)
        {
            // A different process may already own recovery; do not race it.
            throw;
        }
        catch (Exception original)
        {
            try { await rollback().ConfigureAwait(false); }
            catch (RescueDecisionUncertainException uncertain)
            {
                throw new RescueDecisionUncertainException("Rollback ownership is uncertain.", new AggregateException(original, uncertain));
            }
            catch (Exception rollbackFailure) { throw new AggregateException("Display change and rollback failed.", original, rollbackFailure); }
            throw;
        }
    }

    /// <summary>Compatibility adapter for callers that still run synchronously.</summary>
    public static void Execute(Action validate, Action apply, Action verify, Action rollback, CancellationToken cancellationToken) =>
        ExecuteAsync(
            () => { validate(); return Task.CompletedTask; },
            () => { apply(); return Task.CompletedTask; },
            () => { verify(); return Task.CompletedTask; },
            () => { rollback(); return Task.CompletedTask; },
            cancellationToken).GetAwaiter().GetResult();
}
