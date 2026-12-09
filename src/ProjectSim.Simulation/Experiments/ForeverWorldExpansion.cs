using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record FoodExpansionStatistics(FoodType FoodType, int PreviousSources, int Sources, int PreviousCapacity,
    int Capacity, int FoodPreserved, int FoodRedistributed, double PreviousUnitsPerSecond, double UnitsPerSecond);

public sealed record WorldExpansionReport(double PreviousWidth, double PreviousHeight, double Width, double Height,
    int PlacementSeed, int[] AddedSourceIds, FoodExpansionStatistics[] Food);

public sealed record WorldExpansionResult(EcosystemCheckpoint Checkpoint, WorldExpansionReport Report);

public static class ForeverWorldExpansion
{
    public const int SourceCapacity = 6;
    public const double Width = 64;
    public const double Height = 48;

    public static WorldExpansionResult Expand(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Width != 32 || original.Height != 24 ||
            original.Sources.Count(source => source.FoodType == FoodType.Apple) != 4 ||
            original.Sources.Count(source => source.FoodType == FoodType.Berry) != 3 ||
            checkpoint.Sources.Length != original.Sources.Length)
            throw new InvalidDataException("World expansion requires the existing 32 by 24 world with four apple and three berry sources.");

        var definitions = original.Sources.Select(source => source with
        {
            Capacity = SourceCapacity,
            InitialFood = Math.Min(source.InitialFood, SourceCapacity),
            ProductionIntervalSeconds = source.FoodType == FoodType.Apple ? 192 : 184,
            ProductionVariationSeconds = source.FoodType == FoodType.Apple ? 32 : 28
        }).ToList();
        var now = checkpoint.SimulatedSeconds;
        var states = checkpoint.Sources.Select(source => source with
        {
            AvailableFood = Math.Min(source.AvailableFood, SourceCapacity),
            NextProductionAt = now + (source.NextProductionAt - now) * 4
        }).ToList();
        var nextIdentity = checkpoint.LastAllocatedEntityId;
        var added = new List<int>();
        var placementSeed = unchecked(original.Seed ^ 0x4F12A7B3);
        var random = new DeterministicRandom(placementSeed);

        // Independent random placements within broad regions retain natural variation in density.
        AddRegion(1, 1, 1, 31, 1, 23);
        AddRegion(4, 3, 33, 63, 1, 23);
        AddRegion(4, 2, 1, 31, 25, 47);
        AddRegion(3, 3, 33, 63, 25, 47);

        var statistics = new List<FoodExpansionStatistics>();
        foreach (var foodType in Enum.GetValues<FoodType>())
        {
            var oldIndices = Enumerable.Range(0, original.Sources.Length).Where(index => original.Sources[index].FoodType == foodType).ToArray();
            var newIndices = Enumerable.Range(original.Sources.Length, definitions.Count - original.Sources.Length)
                .Where(index => definitions[index].FoodType == foodType).ToArray();
            var overflow = oldIndices.Sum(index => checkpoint.Sources[index].AvailableFood - states[index].AvailableFood);
            if (overflow > newIndices.Length * SourceCapacity)
                throw new InvalidDataException("Expanded sources cannot retain all available food.");
            for (var index = 0; index < newIndices.Length; index++)
            {
                var food = overflow / newIndices.Length + (index < overflow % newIndices.Length ? 1 : 0);
                states[newIndices[index]] = states[newIndices[index]] with { AvailableFood = food };
            }
            var previousFood = oldIndices.Sum(index => checkpoint.Sources[index].AvailableFood);
            var preservedFood = Enumerable.Range(0, definitions.Count).Where(index => definitions[index].FoodType == foodType)
                .Sum(index => states[index].AvailableFood);
            if (previousFood != preservedFood) throw new InvalidDataException("Expansion changed available food totals.");
            statistics.Add(new(foodType, oldIndices.Length, oldIndices.Length + newIndices.Length,
                oldIndices.Sum(index => original.Sources[index].Capacity), (oldIndices.Length + newIndices.Length) * SourceCapacity,
                previousFood, overflow, oldIndices.Sum(index => 1 / original.Sources[index].ProductionIntervalSeconds),
                (oldIndices.Length + newIndices.Length) / (foodType == FoodType.Apple ? 192d : 184d)));
        }

        var config = original with { Width = Width, Height = Height, Sources = definitions.ToArray() };
        config.Validate();
        return new(checkpoint with { Config = config, Sources = states.ToArray(), LastAllocatedEntityId = nextIdentity },
            new(original.Width, original.Height, Width, Height, placementSeed, added.ToArray(), statistics.ToArray()));

        void AddRegion(int apples, int berries, double minX, double maxX, double minY, double maxY)
        {
            foreach (var food in Enumerable.Repeat(FoodType.Apple, apples).Concat(Enumerable.Repeat(FoodType.Berry, berries)))
            {
                Position position = default;
                var placed = false;
                for (var attempt = 0; attempt < 10000; attempt++)
                {
                    position = new(minX + random.NextDouble() * (maxX - minX), minY + random.NextDouble() * (maxY - minY));
                    if (definitions.All(source => source.Position.DistanceTo(position) >= 2.5)) { placed = true; break; }
                }
                if (!placed) throw new InvalidDataException("Unable to place expanded food sources with the requested spacing.");
                var template = definitions.First(source => source.FoodType == food);
                definitions.Add(template with { Position = position, InitialFood = 0 });
                var id = checked(++nextIdentity);
                states.Add(new(id, 0, now + random.NextDouble() * template.ProductionIntervalSeconds));
                added.Add(id);
            }
        }
    }
}
