namespace Marionette.Skyrim.App;

/// <summary>A body observed by a serial host behavior. Commands expire when control changes.</summary>
public sealed class SkyrimPlayableBody
{
    private readonly SkyrimBodyControl control;

    internal SkyrimPlayableBody(SkyrimBodyControl control, SkyrimBodyLease lease, BodyControlObservation observation)
    {
        this.control = control;
        Lease = lease;
        Observation = observation;
    }

    public SkyrimBodyLease Lease { get; }
    public BodyControlObservation Observation { get; }

    public ValueTask<BodyGameplaySnapshot> ObserveGameplayAsync(CancellationToken token = default)
    {
        RequireActive();
        return control.ObserveGameplayAsync(token);
    }

    public ValueTask<BodyGameplaySnapshot> DamageVitalAsync(SkyrimVital vital, float amount, CancellationToken token = default)
    {
        RequireActive();
        return control.DamageVitalAsync(vital, amount, token);
    }

    private void RequireActive()
    {
        if (!ReferenceEquals(control.Lease, Lease) || control.Observation.Phase != "active")
        {
            throw new InvalidOperationException("playable_body_no_longer_active");
        }
    }
}
