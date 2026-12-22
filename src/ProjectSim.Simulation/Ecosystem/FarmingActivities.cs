using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record SowCropRequest(int PlotId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Sow farm plot {PlotId}";
    public override Activity<EcosystemActorContext> Create() => new SowCropActivity(PlotId);
}

public sealed class SowCropActivity(int plotId) : Activity<EcosystemActorContext>("SowCrop")
{
    private FarmPlot? plot;
    internal bool HasReservation { get; private set; }
    internal int? CommittedFoodYield { get; private set; }
    public override int? TargetId => plotId;
    public override double? DurationSeconds => plot?.Crop.SowingSeconds;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        plot = context.World.FindFarmPlot(plotId);
        if (!context.IsEligible || context.Actor is not Animal animal || !context.World.AccessibleFarmPlot(animal, plot) ||
            plot is not { State: PlotState.Prepared, SowingReserved: false } ||
            !animal.Inventory!.TryReserveUnit(plot.Crop.SeedResource, plot.Crop.RequiredSeeds))
        {
            Reason = "Plot unavailable, out of range, or insufficient seeds";
            return ActivityOutcome.Fail;
        }
        CommittedFoodYield = plot.Crop.FoodYield;
        ReservePlot();
        context.World.LeaveShelter(animal);
        return ActivityOutcome.Continue;
    }

    private void ReservePlot()
    {
        plot!.SowingReserved = true;
        HasReservation = true;
    }

    internal bool RestorePlot(EcosystemActorContext context, bool reserved, double elapsed, int? committedFoodYield)
    {
        plot = context.World.FindFarmPlot(plotId);
        if (!reserved) return committedFoodYield is null;
        if (!context.World.AccessibleFarmPlot(context.Animal, plot) || plot is not { State: PlotState.Prepared, SowingReserved: false } ||
            elapsed + 1e-9 >= plot.Crop.SowingSeconds || committedFoodYield is < 1 or > 100000 ||
            context.Animal.Inventory!.Available < plot.Crop.RequiredSeeds ||
            !context.Animal.Inventory.Accepts(plot.Crop.SeedResource)) return false;
        // The saved inventory already excludes the reserved seeds. Recreate only the slots needed for a refund.
        for (var index = 0; index < plot.Crop.RequiredSeeds; index++)
            context.Animal.Inventory.TryReserveSlot(plot.Crop.SeedResource);
        CommittedFoodYield = committedFoodYield ?? plot.Crop.FoodYield;
        ReservePlot();
        return true;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds)
    {
        context.World.RecordFarmingWork(context.Animal, Math.Min(seconds, plot!.Crop.SowingSeconds - (ElapsedSeconds - seconds)));
        return ElapsedSeconds + 1e-9 >= DurationSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }

    protected override void OnComplete(EcosystemActorContext context)
    {
        Release(context.Animal, refund: false);
        plot!.Sow(context.World.Clock.SimulatedSeconds, context.Animal.Id, CommittedFoodYield!.Value);
        context.World.RecordCropSown(context.Animal, plot);
    }

    protected override void OnAbort(EcosystemActorContext context) => Release(context.Animal, refund: true);

    private void Release(Animal animal, bool refund)
    {
        if (!HasReservation) return;
        HasReservation = false;
        plot!.SowingReserved = false;
        for (var index = 0; index < plot.Crop.RequiredSeeds; index++)
            animal.Inventory!.ReleaseSlot(plot.Crop.SeedResource, fill: refund);
    }
}

public sealed record HarvestCropRequest(int PlotId, FoodType Resource) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Harvest {Resource} from farm plot {PlotId}";
    public override Activity<EcosystemActorContext> Create() => new HarvestCropActivity(PlotId, Resource);
}

public sealed class HarvestCropActivity(int plotId, FoodType resource) : Activity<EcosystemActorContext>("HarvestCrop")
{
    private FarmPlot? plot;
    internal bool HasReservation { get; private set; }
    public override int? TargetId => plotId;
    public override double? DurationSeconds => plot?.Crop.HarvestSecondsPerUnit;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        plot = context.World.FindFarmPlot(plotId);
        if (!context.IsEligible || context.Actor is not Animal animal || !context.World.AccessibleFarmPlot(animal, plot) ||
            resource == plot!.Crop.SeedResource && !EcosystemSimulation.HasMaterialRoom(animal) || !TryReserve(animal))
        {
            Reason = "Harvest unavailable, out of range, or no available inventory capacity";
            return ActivityOutcome.Fail;
        }
        context.World.LeaveShelter(animal);
        return ActivityOutcome.Continue;
    }

    private bool TryReserve(Animal animal)
    {
        var inventory = animal.Inventory!;
        if (!inventory.TryReserveSlot(resource)) return false;
        if (!plot!.ReserveHarvest(resource))
        {
            inventory.ReleaseSlot(resource, fill: false);
            return false;
        }
        HasReservation = true;
        return true;
    }

    internal bool RestorePlot(EcosystemActorContext context, bool reserved, double elapsed)
    {
        plot = context.World.FindFarmPlot(plotId);
        return !reserved || context.World.AccessibleFarmPlot(context.Animal, plot) &&
            elapsed + 1e-9 < plot!.Crop.HarvestSecondsPerUnit && TryReserve(context.Animal);
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds)
    {
        context.World.RecordFarmingWork(context.Animal, Math.Min(seconds, plot!.Crop.HarvestSecondsPerUnit - (ElapsedSeconds - seconds)));
        return ElapsedSeconds + 1e-9 >= DurationSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }

    protected override void OnComplete(EcosystemActorContext context)
    {
        var yield = plot!.FoodYieldAtSowing!.Value;
        Release(context.Animal, collected: true);
        context.World.RecordCropHarvested(context.Animal, plot, resource, yield);
    }

    protected override void OnAbort(EcosystemActorContext context) => Release(context.Animal, collected: false);

    private void Release(Animal animal, bool collected)
    {
        if (!HasReservation) return;
        HasReservation = false;
        plot!.ReleaseHarvest(resource, collected);
        animal.Inventory!.ReleaseSlot(resource, fill: collected);
    }
}
