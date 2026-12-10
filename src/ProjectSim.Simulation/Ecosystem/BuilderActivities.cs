using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record GatherMaterialRequest(int SourceId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Gather material from {SourceId}";
    public override Activity<EcosystemActorContext> Create() => new GatherMaterialActivity(SourceId);
}
public sealed class GatherMaterialActivity(int sourceId) : Activity<EcosystemActorContext>("GatherMaterial")
{
    private MaterialSource? source;
    private double? duration;
    internal bool HasReservation { get; private set; }
    public override int? TargetId => sourceId;
    public override double? DurationSeconds => duration;
    internal static double Duration(Animal animal, MaterialSource source) => source.Config.GatherDurationSeconds *
        (source.Config.Resource == FoodType.Wood && animal.Inventory!.Quantity(FoodType.StoneAxe) > 0 ? .5 : 1);
    internal static bool CanGather(Animal animal, MaterialSource? source) => animal.Species.Human is not null && source is not null &&
        animal.Position.DistanceTo(source.Position) <= source.Config.InteractionRange;
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        source = context.World.FindMaterialSource(sourceId);
        if (!context.IsEligible || context.Actor is not Animal animal || !CanGather(animal, source) ||
            !EcosystemSimulation.HasMaterialRoom(animal) || !animal.Inventory!.TryReserveSlot(source!.Config.Resource)) return ActivityOutcome.Fail;
        if (!source!.Reserve())
        {
            animal.Inventory.ReleaseSlot(source.Config.Resource, false);
            return ActivityOutcome.Fail;
        }
        context.World.LeaveShelter(animal);
        duration = Duration(animal, source);
        HasReservation = true;
        return ActivityOutcome.Continue;
    }
    internal void RestoreSource(MaterialSource? restoredSource, double? seconds, bool reserved)
    {
        source = restoredSource;
        duration = seconds;
        HasReservation = reserved;
        if (reserved) source!.RestoreReservation();
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds)
    {
        if (source!.Config.Resource == FoodType.RootVegetableSeed)
            context.World.RecordFarmingWork(context.Animal, Math.Min(seconds, duration!.Value - (ElapsedSeconds - seconds)));
        return ElapsedSeconds + 1e-9 >= duration ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }
    protected override void OnComplete(EcosystemActorContext context)
    {
        Release(context.Animal, true);
        context.World.RecordMaterialGather(context.Animal, source!.Config.Resource);
    }
    protected override void OnAbort(EcosystemActorContext context) => Release(context.Animal, false);
    private void Release(Animal animal, bool completed)
    {
        if (!HasReservation) return;
        HasReservation = false;
        source!.Release(completed);
        animal.Inventory!.ReleaseSlot(source.Config.Resource, completed);
    }
}

public sealed record CraftRequest(RecipeKind Recipe) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Craft {Recipe}";
    public override Activity<EcosystemActorContext> Create() => new CraftActivity(Recipe);
}
public sealed class CraftActivity(RecipeKind recipeKind) : Activity<EcosystemActorContext>("Craft")
{
    private readonly Recipe? recipe = Recipes.Find(recipeKind);
    private int ExtraOutputSlots => Math.Max(0, recipe!.OutputQuantity - recipe.Inputs.Values.Sum());
    internal bool HasReservation { get; private set; }
    public RecipeKind RecipeKind => recipeKind;
    public override double? DurationSeconds => recipe?.WorkSeconds;
    internal bool ConditionsMet(EcosystemActorContext context) => context.Actor is Animal { Species.Human: not null, Inventory: { } inventory } animal &&
        recipe is not null && inventory.Accepts(recipe.Output) && inventory.Quantity(recipe.Output) == 0 &&
        (!recipe.RequiresShelter || animal.ShelterId is int shelterId && context.World.IsSheltered(animal, shelterId));
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if (!context.IsEligible || !ConditionsMet(context)) return ActivityOutcome.Fail;
        var inventory = context.Animal.Inventory!;
        if (recipe!.Inputs.Any(pair => inventory.Quantity(pair.Key) < pair.Value) ||
            inventory.Available < ExtraOutputSlots) return ActivityOutcome.Fail;
        foreach (var pair in recipe.Inputs)
            for (var index = 0; index < pair.Value; index++)
                if (!inventory.TryReserveUnit(pair.Key)) throw new InvalidOperationException("Crafting reservation failed after validation.");
        for (var index = 0; index < ExtraOutputSlots; index++)
            if (!inventory.TryReserveSlot(recipe.Output)) throw new InvalidOperationException("Crafting output reservation failed after validation.");
        context.World.LeaveShelter(context.Animal);
        HasReservation = true;
        return ActivityOutcome.Continue;
    }
    internal bool RestoreReservation(Animal animal)
    {
        if (recipe is null) return false;
        var inventory = animal.Inventory!;
        if (inventory.Available < Math.Max(recipe.OutputQuantity, recipe.Inputs.Values.Sum()) ||
            !inventory.Accepts(recipe.Output) || recipe.Inputs.Keys.Any(type => !inventory.Accepts(type))) return false;
        foreach (var pair in recipe.Inputs)
            for (var index = 0; index < pair.Value; index++) inventory.TryReserveSlot(pair.Key);
        for (var index = 0; index < ExtraOutputSlots; index++) inventory.TryReserveSlot(recipe.Output);
        HasReservation = true;
        return true;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) =>
        ElapsedSeconds + 1e-9 >= DurationSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    protected override void OnComplete(EcosystemActorContext context)
    {
        Release(context.Animal, false);
        if (!context.Animal.Inventory!.TryAdd(recipe!.Output, recipe.OutputQuantity)) throw new InvalidOperationException("Crafted output lost its reserved capacity.");
        context.World.RecordToolCrafted(context.Animal);
    }
    protected override void OnAbort(EcosystemActorContext context) => Release(context.Animal, true);
    private void Release(Animal animal, bool refund)
    {
        if (!HasReservation) return;
        HasReservation = false;
        foreach (var pair in recipe!.Inputs)
            for (var index = 0; index < pair.Value; index++) animal.Inventory!.ReleaseSlot(pair.Key, refund);
        for (var index = 0; index < ExtraOutputSlots; index++) animal.Inventory!.ReleaseSlot(recipe.Output, fill: false);
    }
}

public sealed record StartConstructionRequest(int SettlementId, BuildingKind Result = BuildingKind.Shelter) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Start settlement {SettlementId} {Result}";
    public override Activity<EcosystemActorContext> Create() => new StartConstructionActivity(SettlementId, Result);
}
public sealed class StartConstructionActivity(int settlementId, BuildingKind result) : Activity<EcosystemActorContext>("StartConstruction", 0)
{
    public override int? TargetId => settlementId;
    protected override ActivityOutcome OnStart(EcosystemActorContext context) => context.IsEligible && context.Actor is Animal animal &&
        context.World.TryStartConstruction(animal, settlementId, result) ? ActivityOutcome.Complete : ActivityOutcome.Fail;
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}
public sealed record DeliverMaterialRequest(int ProjectId, FoodType Resource, int Quantity) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Deliver {Quantity} {Resource} to project {ProjectId}";
    public override Activity<EcosystemActorContext> Create() => new DeliverMaterialActivity(ProjectId, Resource, Quantity);
}
public sealed class DeliverMaterialActivity(int projectId, FoodType resource, int quantity) : Activity<EcosystemActorContext>("DeliverMaterial", 0)
{
    public override int? TargetId => projectId;
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        var project = context.World.FindProject(projectId);
        if (!context.IsEligible || context.Actor is not Animal { Inventory: { } inventory } animal ||
            !context.World.AccessibleProject(animal, project) || !project!.Deliver(inventory, resource, quantity)) return ActivityOutcome.Fail;
        context.World.LeaveShelter(animal);
        return ActivityOutcome.Complete;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}
public sealed record BuildRequest(int ProjectId, double WorkSeconds) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Build project {ProjectId} for {WorkSeconds} seconds";
    public override Activity<EcosystemActorContext> Create() => new BuildActivity(ProjectId, WorkSeconds);
}
public sealed class BuildActivity(int projectId, double workSeconds) : Activity<EcosystemActorContext>("Build", workSeconds)
{
    public override int? TargetId => projectId;
    internal bool Valid(EcosystemActorContext context) => double.IsFinite(workSeconds) && workSeconds > 0 && context.IsEligible &&
        context.Actor is Animal animal && context.World.AccessibleProject(animal, context.World.FindProject(projectId)) &&
        context.World.FindProject(projectId)!.MaterialsReady;
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if (!Valid(context)) return ActivityOutcome.Fail;
        context.World.LeaveShelter(context.Animal);
        return ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds)
    {
        if (!Valid(context)) return ActivityOutcome.Fail;
        var project = context.World.FindProject(projectId)!;
        var contribution = Math.Min(seconds, Math.Max(0, workSeconds - (ElapsedSeconds - seconds)));
        context.World.ContributeWork(context.Animal, project, contribution);
        return project.Completed || ElapsedSeconds + 1e-9 >= workSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }
}
public sealed record EnterShelterRequest(int ShelterId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Enter shelter {ShelterId}";
    public override Activity<EcosystemActorContext> Create() => new EnterShelterActivity(ShelterId);
}
public sealed class EnterShelterActivity(int shelterId) : Activity<EcosystemActorContext>("EnterShelter", 0)
{
    public override int? TargetId => shelterId;
    protected override ActivityOutcome OnStart(EcosystemActorContext context) => context.IsEligible && context.Actor is Animal animal && context.World.TryEnterShelter(animal, shelterId) ? ActivityOutcome.Complete : ActivityOutcome.Fail;
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}
public sealed record RestInShelterRequest(int ShelterId, double RestSeconds) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Rest inside shelter {ShelterId}";
    public override Activity<EcosystemActorContext> Create() => new RestInShelterActivity(ShelterId, RestSeconds);
}
public sealed class RestInShelterActivity(int shelterId, double restSeconds) : Activity<EcosystemActorContext>("RestInShelter", restSeconds)
{
    public override int? TargetId => shelterId;
    internal bool Valid(EcosystemActorContext context) => context.IsEligible && double.IsFinite(restSeconds) && restSeconds > 0 &&
        context.Actor is Animal animal && context.World.IsSheltered(animal, shelterId);
    protected override ActivityOutcome OnStart(EcosystemActorContext context) => Valid(context) ? ActivityOutcome.Continue : ActivityOutcome.Fail;
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => !Valid(context) ? ActivityOutcome.Fail :
        ElapsedSeconds + 1e-9 >= restSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    protected override void OnAbort(EcosystemActorContext context) => context.World.LeaveShelter(context.Animal);
}
public sealed record LeaveShelterRequest : ActivityRequest<EcosystemActorContext>
{
    public override string Label => "Leave shelter";
    public override Activity<EcosystemActorContext> Create() => new LeaveShelterActivity();
}
public sealed class LeaveShelterActivity() : Activity<EcosystemActorContext>("LeaveShelter", 0)
{
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if (!context.IsEligible || context.Actor is not Animal animal) return ActivityOutcome.Fail;
        context.World.LeaveShelter(animal);
        return ActivityOutcome.Complete;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}
