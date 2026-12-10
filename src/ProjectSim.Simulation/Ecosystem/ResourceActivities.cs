using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record GatherRequest(int SourceId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Gather from {SourceId}";
    public override Activity<EcosystemActorContext> Create() => new GatherActivity(SourceId);
}

public sealed class GatherActivity(int sourceId) : Activity<EcosystemActorContext>("Gather")
{
    private FoodSource? source;
    private double? duration;
    internal bool HasReservation { get; private set; }
    public override double? DurationSeconds => duration;
    public override int? TargetId => sourceId;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        source = context.World.FindFood(sourceId);
        if (!context.IsEligible || context.Actor is not Animal { Inventory: { } inventory, Species.Human: { } human } animal ||
            !CanGather(animal, source) || !inventory.TryReserveSlot(source!.FoodType))
        {
            Reason = "Incompatible source, out of range, or no available inventory capacity";
            return ActivityOutcome.Fail;
        }
        duration = human.GatherDurationSeconds;
        if (!source.ReserveGather())
        {
            inventory.ReleaseSlot(source.FoodType, fill: false);
            Reason = "No food available";
            return ActivityOutcome.Fail;
        }
        HasReservation = true;
        return ActivityOutcome.Continue;
    }

    internal static bool CanGather(Animal animal, FoodSource? source) =>
        source is { ExpiresAt: null } && animal.Species.CompatibleFoodTypes.Contains(source.FoodType) &&
        animal.Position.DistanceTo(source.Position) <= source.Config.InteractionRange;

    internal void RestoreSource(FoodSource? restoredSource, double? seconds, bool reserved)
    {
        source = restoredSource;
        duration = seconds;
        HasReservation = reserved;
        if (reserved) source!.RestoreGatherReservation();
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) =>
        ElapsedSeconds + 1e-9 >= duration ? ActivityOutcome.Complete : ActivityOutcome.Continue;

    protected override void OnComplete(EcosystemActorContext context)
    {
        Release(context.Animal.Inventory!, completed: true);
        context.World.RecordGather();
        context.World.RecordIndividualGather(context.Animal, source!.FoodType);
    }

    protected override void OnAbort(EcosystemActorContext context) => Release(context.Animal.Inventory!, completed: false);

    private void Release(Inventory inventory, bool completed)
    {
        if (!HasReservation) return;
        HasReservation = false;
        source!.ReleaseGather(returnFood: !completed);
        inventory.ReleaseSlot(source.FoodType, fill: completed);
    }
}

public sealed record ConsumeFromInventoryRequest(FoodType FoodType) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Consume carried {FoodType}";
    public override Activity<EcosystemActorContext> Create() => new ConsumeFromInventoryActivity(FoodType);
}

public sealed class ConsumeFromInventoryActivity(FoodType foodType) : Activity<EcosystemActorContext>("ConsumeFromInventory")
{
    private FoodSourceConfig? food;
    internal bool HasReservation { get; private set; }
    internal FoodType FoodType => foodType;
    public override double? DurationSeconds => food?.ConsumptionDurationSeconds;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        food = context.World.FindStoredFood(foodType);
        if (!context.IsEligible || context.Actor is not Animal { Inventory: { } inventory } animal ||
            food is null || !animal.Species.CompatibleFoodTypes.Contains(foodType) || !inventory.TryReserveUnit(foodType))
        {
            Reason = "No compatible food in inventory";
            return ActivityOutcome.Fail;
        }
        HasReservation = true;
        return DurationSeconds == 0 ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }

    internal void RestoreFood(FoodSourceConfig? definition, bool reserved)
    {
        food = definition;
        HasReservation = reserved;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) =>
        ElapsedSeconds + 1e-9 >= DurationSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;

    protected override void OnComplete(EcosystemActorContext context)
    {
        HasReservation = false;
        context.Animal.Inventory!.ReleaseSlot(foodType, fill: false);
        context.World.RecordMeal(context.Animal, foodType);
        context.Animal.Feed(food!.EnergyPerUnit);
        context.Animal.Hydrate(food.HydrationPerUnit);
        context.World.RecordInventoryMeal();
    }

    protected override void OnAbort(EcosystemActorContext context)
    {
        if (!HasReservation) return;
        HasReservation = false;
        context.Animal.Inventory!.ReleaseSlot(foodType, fill: true);
    }
}

public sealed record DepositRequest(int TargetId, FoodType FoodType, int Quantity = 1) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Deposit {Quantity} {FoodType} into {TargetId}";
    public override Activity<EcosystemActorContext> Create() => new TransferActivity(TargetId, FoodType, Quantity, deposit: true);
}

public sealed record WithdrawRequest(int TargetId, FoodType FoodType, int Quantity = 1) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Withdraw {Quantity} {FoodType} from {TargetId}";
    public override Activity<EcosystemActorContext> Create() => new TransferActivity(TargetId, FoodType, Quantity, deposit: false);
}

// Both sides are changed together at the start boundary. No pending state owns the transferred units.
internal sealed class TransferActivity(int targetId, FoodType foodType, int quantity, bool deposit)
    : Activity<EcosystemActorContext>(deposit ? "Deposit" : "Withdraw", 0)
{
    public override int? TargetId => targetId;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if (!context.IsEligible || context.Actor is not Animal { Inventory: { } inventory } actor ||
            context.World.InventoryInRange(actor, targetId, deposit) is not { } target ||
            (!deposit && (foodType.IsMaterial() || foodType == FoodType.RootVegetableSeed) && !EcosystemSimulation.HasMaterialRoom(actor, quantity)) ||
            !(deposit ? inventory.TryTransferTo(target, foodType, quantity) : target.TryTransferTo(inventory, foodType, quantity)))
        {
            Reason = "Incompatible inventory, out of range, or insufficient resources or capacity";
            return ActivityOutcome.Fail;
        }

        context.World.RecordTransfer(foodType, deposit, quantity);
        context.World.RecordIndividualTransfer(actor, targetId, foodType, deposit, quantity);
        return ActivityOutcome.Complete;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}
