# Fork on attack projectiles (SKILL-08)

On **PoE2 1.0, Steam build 27643583**, the private support data gives Fork to projectile skills, excludes `ProjectileNoCollision` and applies 30% less damage after forking. Some attacks, including Lightning Spear, also carry `projectiles_cannot_fork`. Regenerate the gem and support data together. The old gem-only export counted the penalty on every hit.

## Resolution

The [Fork keyword](https://poe2db.tw/us/Fork) describes two children at the first eligible impact. [Projectile behavior](https://www.poe2wiki.net/wiki/Projectile) places pierce before fork and chain after fork. An attack that always pierces never spends its fork.

Each supported primary shot can fork once. Both children start at the struck monster, keep the remaining flight distance and speed, and share the original shot’s record of hits. A child can chain, but neither child can strike a target that either has already hit. The parent hit keeps its original damage. The child hits take the data’s multiplier, including after chaining.

The server uses **±60°** from the incoming direction, following the [projectile guide](https://poe2.stratlore.com/en/guides/projectile-pierce-fork-chain-return/). This angle has no independent live measurement on the target build. The tests exercise server collisions only. Ground landings, follow-up shards, spells, random forks and extra forks from equipment are outside this implementation.

## Reproduce

Run from the repository root with the .NET 10 SDK.

```powershell
dotnet test tests/GameServer.Core.Tests -c Release --filter FullyQualifiedName~AttackSkillsPoe2TestsPierceChain
python -B scripts/re/poe2/test_gems.py
```

The [attack tests](../../tests/GameServer.Core.Tests/AttackSkillsPoe2TestsPierceChain.cs) use fixed monster positions and a 10-damage bow. The parent hits for 10 and each branch for 7. Other cases rotate the shot, block one path with a wall, put monsters beyond range, converge two chains on one target and remove the support during flight. A second pair of targets would catch an erroneous second fork. The [export test](../../scripts/re/poe2/test_gems.py) checks that a conditional penalty leaves an unconditional bonus intact.
