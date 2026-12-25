# Snowstorm

Snowstorm is a third-person roguelite about building a base and fighting alongside it. Explore a seeded snowy island, choose a site, then place a core to trigger organized attacks. The core must survive. Players can respawn. Day and night escalate toward a boss, with optional endless play. Runs build power. Permanent unlocks expand the available defenses.

**First playable milestone.** Fire a massive projectile into a distant, approaching crowd and scatter enough enemies that the impact is worth repeating.

## Design commitments

- Keep a single third-person view for traversal, building and manually aimed primary fire. Aim for responsive movement at 3–4 on our six-point mobility scale, with extreme mobility possible through upgrades.
- Reward positioning, physics, modular construction and interconnected production. Leave room to test swarming, climbing, structural failure and selective ragdolls.
- Use original assets, strong silhouettes, cold dusk light and warm points of contrast. No paid assets or paid dependencies. Discuss new libraries before adoption.
- Leave routine survival upkeep, stamina and durability out. Keep advanced mechanics open until the basics feel good.

## Technical baseline

Unity **6000.3.13f1** with C# for PC. Develop on Apple Silicon and validate on Windows. The supplied package manifest declares the following direct dependencies.

| Package | Version |
| --- | --- |
| Universal RP | 17.3.0 |
| Input System | 1.19.0 |
| Cinemachine | 3.1.8 |

Use GameObjects for local input, camera and presentation. Start with a CharacterController for the single player. Introduce Entities and Entities Graphics with the first crowd, then add Burst, Jobs, Collections and Unity Physics as the experiments warrant. Treat built-in 3D physics and ECS physics as separate worlds. Decide explicitly how they exchange positions, hits and impulses when an interaction needs it.

## Development habits

- Keep game assets under `Assets/Snowstorm/`. Use Git, keep Unity metadata with its assets and use LFS where warranted.
- Steven implements in his IDE. Deliver complete new files, focused edits, Inspector settings and a short playable test. Wait for his results before building on a change.
- Explain unfamiliar ECS concepts through a concrete gameplay problem. Verify version-sensitive APIs with official documentation.
- Start small and measure. Target 60 FPS where practical. Record hardware, build type, frame times and separate simulated, visible and physics counts when benchmarking.
- Keep current progress and unresolved issues in `STATE.md`. Update at meaningful checkpoints.
