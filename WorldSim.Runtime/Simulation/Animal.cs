using System;
using System.Linq;
using WorldSim.Simulation.Ecology;

namespace WorldSim.Simulation;

public enum AnimalKind
{
    Herbivore,
    Predator
}

public abstract class Animal
{
    public (int x, int y) Pos;
    public abstract AnimalKind Kind { get; }

    public bool IsAlive { get; internal protected set; } = true;

    protected int Speed { get; init; }
    protected int Vision { get; init; }

    protected readonly Random _rng;

    // Toggle that enforces StepTowards only occurring every second invocation.
    // True means the next StepTowards call is allowed; after allowing it we set it to false.
    private bool _allowStep = true;
    private (int x, int y) _lastPosForStuck;
    private int _stuckFrames;

    protected Animal((int x, int y) pos, int speed, int vision, Random rng)
    {
        Pos = pos;
        Speed = Math.Max(1, speed);
        Vision = Math.Max(1, vision);
        _rng = rng;
        _lastPosForStuck = pos;
    }

    // Chance [0..1) to actually perform a RandomStep when RandomStep is invoked.
    // Default 1.0 (always do RandomStep). Subclasses can override to reduce wandering frequency.
    protected virtual double RandomStepChance => 0.7;

    // Factory: produces either Herbivore (prey) or Predator (carnivore)
    public static Animal Spawn((int x, int y) pos, Random rng)
    {
        // Simple ratio: 70% herbivores, 30% predators
        return rng.NextDouble() < 0.7
            ? new Herbivore(pos, rng)
            : new Predator(pos, rng);
    }

    public abstract void Update(World w, float dt);

    protected static int Manhattan((int x, int y) a, (int x, int y) b)
        => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);

    protected void StepTowards(World w, (int x, int y) target, int maxStep)
    {
        // Enforce "only move every other tick" semantics.
        // If not allowed this tick, flip the toggle so next call is allowed and skip movement now.
        if (!_allowStep)
        {
            _allowStep = true;
            return;
        }

        // Consume this tick's movement allowance.
        _allowStep = false;

        int remaining = Math.Max(1, maxStep);
        int cx = Pos.x, cy = Pos.y;

        while (remaining-- > 0 && (cx != target.x || cy != target.y))
        {
            int dx = target.x - cx;
            int dy = target.y - cy;

            int nx = cx, ny = cy;
            if (Math.Abs(dx) >= Math.Abs(dy))
                nx += Math.Sign(dx);
            else
                ny += Math.Sign(dy);

            nx = Math.Clamp(nx, 0, w.Width - 1);
            ny = Math.Clamp(ny, 0, w.Height - 1);

            if (!w.IsMovementBlocked(nx, ny, moverColonyId: -1))
            {
                cx = nx;
                cy = ny;
            }
            else
            {
                break; // stop if water blocks the way
            }
        }

        Pos = (cx, cy);

        if (Pos == _lastPosForStuck)
        {
            _stuckFrames++;
            if (_stuckFrames >= 3)
            {
                ForceRandomStep(w, maxStep);
                _stuckFrames = 0;
                w.ReportAnimalStuckRecovery();
            }
        }
        else
        {
            _stuckFrames = 0;
            _lastPosForStuck = Pos;
        }
    }

    protected void RandomStep(World w, int maxStep)
    {
        // Probabilistic early-out: only attempt a random step with some chance.
        if (_rng.NextDouble() >= RandomStepChance)
            return;

        // Align animal wander speed with people: at most 1 tile step (4/8-neighborhood)
        int step = 1;

        int tries = 6;
        for (int i = 0; i < tries; i++)
        {
            int nx = Math.Clamp(Pos.x + _rng.Next(-step, step + 1), 0, w.Width - 1);
            int ny = Math.Clamp(Pos.y + _rng.Next(-step, step + 1), 0, w.Height - 1);
            if (w.GetTile(nx, ny).Ground != Ground.Water)
            {
                Pos = (nx, ny);
                return;
            }
        }
        // if blocked by water around, stay in place
    }

    protected void ForceRandomStep(World w, int maxStep)
    {
        int step = Math.Max(1, maxStep);
        int tries = 8;
        for (int i = 0; i < tries; i++)
        {
            int nx = Math.Clamp(Pos.x + _rng.Next(-step, step + 1), 0, w.Width - 1);
            int ny = Math.Clamp(Pos.y + _rng.Next(-step, step + 1), 0, w.Height - 1);
            if (w.GetTile(nx, ny).Ground != Ground.Water)
            {
                Pos = (nx, ny);
                _lastPosForStuck = Pos;
                return;
            }
        }
    }
}

public sealed class Herbivore : Animal
{
    public override AnimalKind Kind => AnimalKind.Herbivore;

    public Herbivore((int x, int y) pos, Random? rng = null) : base(pos, speed: 1, vision: 5, rng ?? Random.Shared) { }

    internal Herbivore(
        (int x, int y) pos,
        Random? rng,
        float energy,
        float age = AnimalLifecycleModel.HerbivoreMaturitySeconds,
        float reproductionCooldown = 0f)
        : this(pos, rng)
    {
        Energy = Math.Clamp(energy, 0f, AnimalLifecycleModel.HerbivoreMaxEnergy);
        Age = Math.Max(0f, age);
        ReproductionCooldown = Math.Max(0f, reproductionCooldown);
    }

    public float Energy { get; private set; } = AnimalLifecycleModel.HerbivoreInitialEnergy;
    public float Age { get; private set; } = AnimalLifecycleModel.HerbivoreMaturitySeconds;
    public float StarvationPressure { get; private set; }
    public float ReproductionCooldown { get; private set; }
    public float MigrationPressure { get; private set; }

    bool _reportedStarvation;

    // Herbivores wander less frequently
    protected override double RandomStepChance => 0.5;

    public override void Update(World w, float dt)
    {
        if (!IsAlive) return;

        // If spawned on water, immediately disappear
        if (w.GetTile(Pos.x, Pos.y).Ground == Ground.Water)
        {
            IsAlive = false;
            return;
        }

        var lifecycle = AnimalLifecycleModel.TickHerbivore(
            Energy,
            Age,
            StarvationPressure,
            ReproductionCooldown,
            MigrationPressure,
            dt);
        Energy = lifecycle.Energy;
        Age = lifecycle.Age;
        StarvationPressure = lifecycle.StarvationPressure;
        ReproductionCooldown = lifecycle.ReproductionCooldown;
        MigrationPressure = lifecycle.MigrationPressure;
        var grazedThisTick = false;

        if (lifecycle.Starved)
        {
            if (TryEatNearbyFood(w))
            {
                Energy = AnimalLifecycleModel.ApplyHerbivoreGrazing(Energy);
                StarvationPressure = 0f;
                grazedThisTick = true;
            }
            else
            {
                MarkStarved(w);
                return;
            }
        }

        // Look for nearest predator in vision
        Predator? nearestPred = null;
        int best = int.MaxValue;

        foreach (var a in w._animals)
        {
            if (a is Predator p && p.IsAlive)
            {
                int d = Manhattan(Pos, p.Pos);
                if (d < best)
                {
                    best = d;
                    nearestPred = p;
                }
            }
        }

        if (nearestPred != null && best <= Vision)
        {
            // Flee: step in opposite direction from predator (no extra speed boost)
            var (px, py) = nearestPred.Pos;
            var target = (x: Pos.x + Math.Clamp(Pos.x - px, -1, 1) * Speed,
                          y: Pos.y + Math.Clamp(Pos.y - py, -1, 1) * Speed);
            target = (Math.Clamp(target.x, 0, w.Width - 1), Math.Clamp(target.y, 0, w.Height - 1));
            StepTowards(w, target, Speed);
        }
        else if (!grazedThisTick && TryEatNearbyFood(w))
        {
            Energy = AnimalLifecycleModel.ApplyHerbivoreGrazing(Energy);
            StarvationPressure = 0f;
        }
        else if (TryMoveTowardsFood(w))
        {
            // move purposefully to food when calm
        }
        else if (MigrationPressure >= AnimalLifecycleModel.HerbivoreMigrationPressureThreshold && TryMigrate(w))
        {
            MigrationPressure = 0f;
        }
        else
        {
            // Wander calmly
            RandomStep(w, Speed);
        }

        TryReproduce(w);
    }

    private bool TryEatNearbyFood(World w)
    {
        return w.TryConsumePlantFoodByAnimal(Pos, 1);
    }

    private bool TryMoveTowardsFood(World w)
    {
        (int x, int y)? bestPos = null;
        int bestDist = int.MaxValue;

        for (int dy = -Vision; dy <= Vision; dy++)
        {
            for (int dx = -Vision; dx <= Vision; dx++)
            {
                int nx = Pos.x + dx;
                int ny = Pos.y + dy;
                if (nx < 0 || ny < 0 || nx >= w.Width || ny >= w.Height) continue;

                int md = Math.Abs(dx) + Math.Abs(dy);
                if (md == 0 || md > Vision) continue;

                var node = w.GetTile(nx, ny).Node;
                if (node == null || node.Type != Resource.Food || node.Amount <= 0) continue;

                if (md < bestDist)
                {
                    bestDist = md;
                    bestPos = (nx, ny);
                }
            }
        }

        if (bestPos == null)
            return false;

        StepTowards(w, bestPos.Value, Speed);
        return true;
    }

    private bool TryMigrate(World w)
    {
        var before = Pos;
        if (!w.TryFindHerbivoreMigrationTarget(Pos, Vision, out var target))
            return false;

        StepTowards(w, target, Speed);
        if (Pos == before)
            return false;

        w.ReportHerbivoreMigration();
        return true;
    }

    private void TryReproduce(World w)
    {
        if (!AnimalLifecycleModel.CanHerbivoreReproduce(
                Energy,
                Age,
                ReproductionCooldown))
            return;

        if (!w.QueueHerbivoreBirth(this))
            return;

        Energy = AnimalLifecycleModel.ApplyHerbivoreReproductionCost(Energy);
        ReproductionCooldown = AnimalLifecycleModel.HerbivoreReproductionCooldownSeconds;
    }

    private void MarkStarved(World w)
    {
        IsAlive = false;
        if (_reportedStarvation)
            return;

        _reportedStarvation = true;
        w.ReportHerbivoreStarvation();
    }
}

public sealed class Predator : Animal
{
    public override AnimalKind Kind => AnimalKind.Predator;


    public Predator((int x, int y) pos, Random? rng = null) : base(pos, speed: 2, vision: 6, rng ?? Random.Shared) { }

    // Mild nerf so herbivores do not collapse too early.
    private const double CaptureSuccessChance = 0.65;
    private const float FeedingRestSeconds = 1f;
    private float _feedingRestRemaining;
    private const float MaxAgeYears = 95f;

    private float _hp = 40f;
    private bool _reportedDeath;
    bool _reportedStarvation;

    internal Predator(
        (int x, int y) pos,
        Random? rng,
        float energy,
        float age = AnimalLifecycleModel.PredatorMaturitySeconds,
        float reproductionCooldown = 0f)
        : this(pos, rng)
    {
        Energy = Math.Clamp(energy, 0f, AnimalLifecycleModel.PredatorMaxEnergy);
        Age = Math.Max(0f, age);
        ReproductionCooldown = Math.Max(0f, reproductionCooldown);
    }

    public float Energy { get; private set; } = AnimalLifecycleModel.PredatorInitialEnergy;
    public float Age { get; private set; }
    public float StarvationPressure { get; private set; }
    public float ReproductionCooldown { get; private set; }

    // Predators wander a bit more often than herbivores
    protected override double RandomStepChance => 0.8;

    public override void Update(World w, float dt)
    {
        if (!IsAlive) return;

        var lifecycle = AnimalLifecycleModel.TickPredator(
            Energy,
            Age,
            StarvationPressure,
            ReproductionCooldown,
            dt);
        Energy = lifecycle.Energy;
        Age = lifecycle.Age;
        StarvationPressure = lifecycle.StarvationPressure;
        ReproductionCooldown = lifecycle.ReproductionCooldown;

        if (Age > MaxAgeYears)
        {
            MarkDead(w);
            return;
        }

        if (lifecycle.Starved)
        {
            MarkStarved(w);
            return;
        }

        _feedingRestRemaining = Math.Max(0f, _feedingRestRemaining - Math.Max(0f, dt));
        if (_feedingRestRemaining == 0f &&
            AnimalLifecycleModel.PredatorMaxEnergy - Energy >= AnimalLifecycleModel.PredatorCaptureEnergyGain)
        {
            Forage(w);
        }

        TryReproduce(w);
    }

    private void Forage(World w)
    {
        // Seek nearest herbivore in vision
        Herbivore? nearestPrey = null;
        int best = int.MaxValue;

        foreach (var a in w._animals)
        {
            if (a is Herbivore h && h.IsAlive)
            {
                int d = Manhattan(Pos, h.Pos);
                if (d < best)
                {
                    best = d;
                    nearestPrey = h;
                }
            }
        }

        if (nearestPrey != null && best <= Vision)
        {
            // Chase
            StepTowards(w, nearestPrey.Pos, Speed);

            // Capture if on same tile
            if (Pos == nearestPrey.Pos && nearestPrey.IsAlive && _rng.NextDouble() < CaptureSuccessChance)
            {
                nearestPrey.IsAlive = false; // prey is removed by World after updates
                Energy = AnimalLifecycleModel.ApplyPredatorCaptureGain(Energy);
                _feedingRestRemaining = FeedingRestSeconds;
                StarvationPressure = 0f;
                w.ReportMeatFromHunt(1);
            }
        }
        else
        {
            if (w.EnablePredatorHumanAttacks && TryHarassNearbyPerson(w))
            {
                Energy = AnimalLifecycleModel.ApplyPredatorHumanHarassGain(Energy);
            }
            else
            {
                // Patrol/wander
                RandomStep(w, Speed);
            }
        }
    }

    private bool TryHarassNearbyPerson(World w)
    {
        Person? nearest = null;
        int best = int.MaxValue;
        foreach (var person in w._people)
        {
            if (person.Health <= 0f)
                continue;

            int d = Manhattan(Pos, person.Pos);
            if (d < best)
            {
                best = d;
                nearest = person;
            }
        }

        if (nearest == null || best > 2)
            return false;

        StepTowards(w, nearest.Pos, Speed);
        if (Pos == nearest.Pos)
        {
            nearest.ApplyDamage(w.PredatorHumanDamage, "Predator");
            w.ReportPredatorHumanHit();
            return true;
        }

        return false;
    }

    internal void ApplyTowerDamage(World w, float damage)
    {
        if (!IsAlive || damage <= 0f)
            return;

        _hp -= damage;
        if (_hp > 0f)
            return;

        MarkDead(w);
    }

    private void MarkDead(World w)
    {
        IsAlive = false;
        if (_reportedDeath)
            return;

        _reportedDeath = true;
        w.ReportPredatorDeath();
    }

    private void MarkStarved(World w)
    {
        IsAlive = false;
        if (_reportedStarvation)
            return;

        _reportedStarvation = true;
        w.ReportPredatorStarvation();
        MarkDead(w);
    }

    private void TryReproduce(World w)
    {
        if (!AnimalLifecycleModel.CanPredatorReproduce(
                Energy,
                Age,
                ReproductionCooldown))
            return;

        if (!w.QueuePredatorBirth(this))
            return;

        Energy = AnimalLifecycleModel.ApplyPredatorReproductionCost(Energy);
        ReproductionCooldown = AnimalLifecycleModel.PredatorReproductionCooldownSeconds;
    }
}
