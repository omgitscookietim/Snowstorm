# Snowstorm development state

**Checkpoint — Experiment 1, first playable movement test**

The first two scripts are ready for manual integration. Compilation and Play Mode results are pending. The next decision is whether strafing, stopping, jumping and camera response feel right at base speed.

## Setup evidence

- Steven confirmed version control is set up. The supplied manifest lists Universal RP 17.3.0, Input System 1.19.0 and Cinemachine 3.1.8. Entities is deferred.
- Earlier Console capture showed recurring `UnityEditor.ObjectListArea+LocalGroup.UpdateAssets` exceptions and GUIClip errors. Resolution is unconfirmed. Clear the Console and check for recurrence before attributing errors to the new scripts.
- Forward+, the setup physics and input checks, and local Play Mode behavior remain unverified here.

## Expected files after integration

| Path | Responsibility |
| --- | --- |
| `Assets/Snowstorm/Scenes/Playground.unity` | Flat test space, wall, hurdle, player and one third-person view |
| `Assets/Snowstorm/Scripts/Player/PlayerDriver.cs` | Project-wide actions, cursor capture, yaw and pitch, movement request |
| `Assets/Snowstorm/Scripts/Player/PlayerMotor.cs` | Planar velocity, grounded jump, gravity and CharacterController collision response |

The test uses the project-wide Player action map. The player root turns with the view. A child handles pitch. Cinemachine Third Person Follow tracks that child. Initial tuning is 7 m/s with a 1.4 m jump and 24 m/s² downward acceleration. These are adjustable starting values.

## Play Mode checkpoint

- [ ] Clean Console before and during play. Click to capture, Esc to release and click to resume.
- [ ] W follows the view at every pitch. Diagonals stay speed-limited. A and D keep the same facing.
- [ ] Jump the hurdle. Verify one jump per press, air steering and a clean landing.
- [ ] Rotate beside the wall. Verify camera pull-in and recovery without self-collision.
- [ ] Record one feel adjustment or accept this baseline before adding enemies.

No performance benchmarks recorded.
