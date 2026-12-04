# E11-H D2-A predator feeding

A predator rests on its tile for one simulated second after a successful capture. It forages again when that interval has elapsed and it can use a full meal. Aging, starvation and reproduction still run during the rest. The deterministic animal tests cover a second prey on the same tile, elapsed time and the full-meal threshold.

## Reproduce the comparison

Run from the repository root in PowerShell, once at baseline `7ebebc54435cee36624d36473fa5fa5dea5bc825` and once on the candidate. Start with a fresh shell and use the same SDK for both. The core runner prints JSON to standard output.

```powershell
$env:WORLDSIM_SCENARIO_LANE = 'core'
$env:WORLDSIM_SCENARIO_SEEDS = '202'
$env:WORLDSIM_SCENARIO_PLANNERS = 'simple'
$env:WORLDSIM_SCENARIO_TICKS = '1200'
$env:WORLDSIM_SCENARIO_DT = '0.25'
$env:WORLDSIM_SCENARIO_OUTPUT = 'json'
dotnet run --project WorldSim.ScenarioRunner/WorldSim.ScenarioRunner.csproj
```

| Seed 202, Simple, 1,200 ticks | Before | With feeding rest and full-meal threshold |
|---|---:|---:|
| First tick with zero herbivores | 779 | 784 |
| First tick with zero predators | 1,111 | No occurrence |
| Living herbivores at the end | 0 | 0 |
| Living predators at the end | 0 | 3 |
| Meat from hunts | 97 | 114 |

Herbivores died out in both runs. Three predators survived to the end of the candidate run. This single seed demonstrates a changed trajectory. Sustained coexistence across seeds remains open.
