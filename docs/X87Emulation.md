# The x87's 80-bit intermediates in single-player

1.22 computes with the x87 FPU. Its sines, cosines and arc tangents stay in an 80-bit register, with a 64-bit mantissa,
until the next instruction takes them. The port computes in doubles, which round them to 53 bits first. Rounding twice
instead of once changes the last bit now and then.

That once changed a battle. In trace s6/303, a ship's distance to its formation leader differed in its last bit
(1.22 6439.518615550071, the port 6439.518615550072, for `Distance(3430, 5450)`). That moved its path point by 2e-12. The
ship sat on the point, so the last bit decided which way it turned, and the battles parted at frame 331.

In single-player, every site of the functions the port runs natively now computes what 1.22's x87 computes, bit for
bit, on every platform: the directions and distances (`nspw_math.Direction` and `Distance`), and the moves, which
multiply by a sine or a cosine, or add one (The moves), and the computer player's (`ComputerStrategy`). The emulator,
which the tests compare the computer player with, computes as 1.22's x87 too (The emulator). With the directions and
distances alone, s6/303 followed 1.22 to its end, and so did every other trace recorded on Windows, but s1/103 and s1/8
as first recorded, which their recordings of 30 November replace (Tests). With the moves and the computer player, the
traces are being replayed again (What is left).

## What 1.22 does

- **Precision control.** 1.22's C runtime sets it to 53 bits at startup (`_controlfp(_PC_53, _MCW_PC)`, called from
  `0x436083`, [Conversion.md](Conversion.md)), and the game's own code never loads a control word (no `fldcw` in
  `0x401000` to `0x436000`). The recorder read the control word on Windows at 46,229 breakpoints in battles, after
  DirectDraw had started: it was `0x27F` (53 bits, round to nearest) at every one. So `fadd`, `fsub`, `fmul` and `fdiv`
  round their results to 53 bits, as doubles do; only their exponent range is wider, which the battle's values never
  reach.
- **Transcendentals.** `fsin`, `fcos` and `fpatan` are not affected by precision control: they leave a 64-bit mantissa.
  That value is then rounded to 53 bits only when it is stored to memory (`fst`/`fstp qword`), or when an arithmetic
  instruction takes it and rounds its own result.
- 1.22 has no `fsqrt`, `fptan` or `fsincos`.

So the port differs only where 1.22 uses a sine, a cosine or an arc tangent before storing it.

A correctly rounded cosine and arc tangent are not enough. Intel's `fpatan` and `fcos` are not correctly rounded to
64 bits: on the computer that recorded the traces (an Intel Core i7-10750H), about 97.4% of `fpatan`'s results and 97.5%
of `fcos`'s are, over a million arguments each. The others differ in the last of the 64 bits, near the halfway points
between two 64-bit values, because the hardware computes with about 67 bits and then rounds. A model in double-double,
correctly rounded, followed s6/303 past frame 331, and parted from it at frame 598.

## Directions and distances

`Direction(dx, dy)` and `Distance(dx, dy)` are 1.22's inline code, as in `set_frmtn_of_ships` (`0x417080`):

1. `fpatan` (`0x417101`, `0x417203`), then `fmul` by 57.2957795131: the direction in degrees, rounded once, to 53 bits.
2. 360 added if it is negative; for the distance, folded into 0 to 90 degrees and multiplied by 0.01745329251994.
3. `fcos` (`0x417265`), then `fdivr` (`0x417267`): `dx` divided by the cosine, rounded once.

With `BattleRules.TranscendentalsKeepX87Precision`, true for 1.22 and false for NSPW NET, `nspw_math` computes steps 1 and 3
with `X87` (`OpenNSPW/OpenNspw/X87.cs`): `X87.Fpatan` and `X87.Fcos` give the 64-bit result as an `Extended` (a 64-bit
mantissa, an exponent and a sign), and `X87.Multiply` and `X87.Divide` take it as `fmul` and `fdivr` do, with the exact
product or quotient rounded once to a double; `X87Shortcut` gives the same doubles faster, and calls `X87` where it
cannot tell (The shortcut, below). Network games keep NSPW NET's doubles (`nspw_math`, the C++ build's).

The rule is read once a frame: `UpdateFrame` sets it for the frame on the game's thread (`nspw_math.KeepX87Precision`,
a `[ThreadStatic]` flag), so that `nspw_math` keeps its signatures and its callers are unchanged.

### The model of Intel's fpatan and fcos
`X87` reproduces the hardware's own schedules, ported from softfpu (`src/x86/transcendental`, version 0.2.3, commit
`bec381a`, MIT License, whose text is at the head of `X87.cs`). Its author reconstructed them from Intel's documents, a
reading of the Pentium's constant ROM and measurements, and compared them with Intel processors over 13.9 billion
executions.

- **Numbers.** A `Dyadic` is a sign, an exponent and a 128-bit significand. Each product is cut to 67 bits, and each sum
  rounded to 64, as the hardware's datapath does; a `Jammed` keeps a sticky bit for what was cut off. π/2 and π are the
  x87's own, to 67 bits (`0x6_487ED511_0B4611A6` and `0xC_90FDAA22_168C234C` × 2^-66).
- **`fcos`.** The argument is reduced by the stored π/2. Below 1/4 the cosine is a series in r², evaluated as two
  chains, the even and the odd coefficients. From 1/4, it starts from a table of sines and cosines at midpoints, 1/16
  apart below 1/2 and 1/8 apart above, and corrects them by short series in the distance to the midpoint.
- **`fpatan`.** The ratio of the smaller to the larger coordinate goes either to a series directly, up to 3/64, or to a
  table of `atan(k/32)`, with a series for `atan((n - bd) / (d + bn))`; then the octant is put back with π and π/2.
- The result is rounded to 64 bits, to nearest, as the register gets it.

It allocates nothing, and computes the same everywhere: it uses integers only.

### The shortcut
`X87` takes some 400 ns for a direction and 450 for a distance's division, against 20 and 5 for doubles, which made a
battle's frame twice as long. `nspw_math` calls `X87Shortcut` (`OpenNSPW/OpenNspw/X87Shortcut.cs`) instead, which
gives the same doubles in about 50 and 40 ns:

1. It estimates the exact arc tangent or cosine as the sum of two doubles, to about 2^-62: from a table of `atan(k/16)`,
   or of `sin(k/16)` and `cos(k/16)`, and short series, with the x87's π and π/2, as `fpatan` puts back the octant and
   `fcos` reduces its argument. The register is within about 2^-63 of the exact value.
2. It multiplies or divides by the estimate, still as two doubles: the exact product or quotient, to about 2^-62.
3. If that lies farther than 2^-59 of it from every midpoint between two doubles, the register's product or quotient
   rounds to the same double, and the shortcut returns it. Otherwise, in about 2% of the calls, it calls `X87`.

The check costs a few operations; the estimate is the cost. The estimates use the four operations and
`Math.FusedMultiplyAdd` only, which round correctly, so they too compute the same everywhere.

### Tests
`X87Tests` compares `X87` with the x87 itself. On Windows x64, which keeps the x87 usable, it runs `fpatan`, `fcos`,
1.22's direction (`fpatan`, `fmul`) and its distance (`fcos`, `fdivp`) natively, through small thunks of machine code,
under control word `0x27F`, and compares every bit:

- `FpatanIsTheX87s`: edge cases, 500,000 vectors of the battle's range and 500,000 of any size.
- `FcosIsTheX87s`: edge cases and 1,000,000 arguments of 0 to π/2.
- `FsinIsTheX87s` and `FcosOfTheMovesIsTheX87s`: edge cases (±0, 2^-68, the multiples of π/2 and of 45°) and 1,000,000
  arguments each, from -2π to 4π, near the multiples of 45° and 90°, and up to ±10^6.
- `MultiplyAndAddAreTheX87s`: `fsin` or `fcos` then `fmul` or `fadd` of a double, 1,000,000 of each, run natively, are
  `X87.Multiply` and `X87.Add`.
- `DirectionAndDistanceAreTheX87s`: 1,000,000 vectors, through `nspw_math.Direction` and `Distance`.
- `TheEmulatorsArithmeticIsTheX87s`: `fsin` and `fcos` multiplied, added and divided, each kept to 64 bits, `fsin` divided
  by a double, and `fcom` of `fsin` with its own rounding, the doubles next to it and others, 1,000,000 of each.
- `TheShortcutsEstimatesAreNearTheRegisters`: `X87Shortcut`'s estimates are within 2^-61 of `X87`'s registers, a
  quarter of its margin, for 1,000,000 vectors, 1,000,000 arguments of the distances' `fcos`, and 1,000,000 of the
  moves' `fsin` and `fcos`. It runs everywhere.
- `TheShortcutGivesX87sDoubles`: `X87Shortcut`'s doubles are `X87`'s, for as many, the moves' products and sums
  included. It runs everywhere.
- `DistanceIs122sWhereS6Of303Parted`: `Distance(3430, 5450)` is 1.22's 6439.518615550071 with the rule, and NSPW NET's
  ...072 without it.

Elsewhere the native tests return without checking. Every trace of 1.22 was replayed with the rule: all 316 follow to
their end, s6/303 included. s1/103 and s1/8 follow in their recordings of 30 November, which replace their first
ones: those part as they did before the rule.

## The moves

1.22's other uses of a sine or a cosine are the moves: `pos + cos(a)*d`. `fsin` or `fcos` leaves its 64 bits in the
register, the `fmul` that takes it rounds the product once, and the `fadd` of the position rounds again, as doubles do.
Two sites add the register to the position directly (`0x415BFF`, `0x415C09`, a target's position one step ahead).

- `X87.Fsin` is `fcos`'s schedule with the quadrant moved by one: the same reduction by the stored π/2, series and
  table. Below 2^-68 it gives the argument itself.
- `X87.Add` is `fadd` of a double to the register, rounded once.
- `X87Shortcut.MultiplySineOrCosine` and `AddSineOrCosine` give the same doubles fast for any angle up to 2^6 radians:
  the remainder after N times the x87's π/2, as two doubles, exactly, then the table of `sin(k/16)` and `cos(k/16)`, as
  for the distances. A remainder below 2^-60, or a result too near a midpoint, goes to `X87`. A heading of exactly 90°,
  180° or 270° leaves some 3e-13, because 1.22's `0.01745329251994` is not π/180; the exact remainder keeps those fast.
- `nspw_math.SinDegreesTimes`, `CosDegreesTimes`, `SinDegreesPlus`, `CosDegreesPlus`, `DivideByCosDegrees` and
  `ArcTangentDegrees` compute each one either way, by the same thread flag as `Direction` and `Distance`. The rule is
  now `BattleRules.TranscendentalsKeepX87Precision`.
- At the sites, `WorldVector.FromDirection(direction, length)` is a move whose cosine and sine the multiplication takes
  from the register, `Angle.CosTimes` and `SinTimes` one component, and `WorldPosition.Ahead` the two additions.
  `WorldVector.FromDirection(direction) * length` stays where 1.22 multiplies a copy it has stored, rounded.

1.22 stores a copy, rounded, and multiplies it, at 6 sites in `fire_now` (`0x410F5B`, `0x41164B`, `0x413D37`, the cosine
and the sine of each), and at one component of a step of 10 in the approaches. There it keeps the register for one
product and takes the copy for the other (`fst` after `fsin` or `fcos`): in `set_pos_of_take_down` and the 4-point case
of `cont_pos_of_take_down` it multiplies the cosine in the register and the sine's copy (`0x417489`, `0x41776E`), in the
3-point case the sine in the register and the cosine's copy (`0x4177F1`). The port follows each.

The port's own branches that 1.22 does not have keep NSPW NET's doubles: the diving attackers' steps of 13 and 300, the
attackers sent off at 600 (`AttackersBreakFormation`), the anti-submarine destroyer's 35, `CheckCourseAhead` and
`HuntSubmarine`.

### Which sites

1.22 has 366 transcendental instructions (162 `fcos`, 105 `fsin`, 99 `fpatan`). 123 are in the functions of
`OpenNspw.Singleplayer`'s 57 translated subroutines (`cpu_strtgy`, `set_cpu_route`, `set_cpu_route2`, the scenarios),
243 in the other functions. Of these 243, 237 use the result at 80 bits; 6 store it at once. The game runs none of the
translated subroutines: it runs their rewrites, `PlanComputerStrategy`, `PlanComputerRoute` and `SetCpuRoute2` (with
`TakeDetour`), and the tests compare those with the emulated originals. Every site is converted in the rewrites, and the
emulator computes the originals' as the x87 does (The emulator).

| Function (1.22) | Port | Sites at 80 bits | |
| --- | --- | --- | --- |
| `fire_now` (`0x40FE10`), every weapon's aim | `FireWeapons` and the functions it calls (etc1.cs) | 85 (+6 stored) | done |
| `cont_fire` (`0x418C30`), the fires' flight | `UpdateFires` and its functions (etc3.cs) | 24 | done |
| `set_pos_of_emrgncy_SHIP` (`0x415F40`), evasions | `SetShipEmergencyDestination`, `EvadeShip`, `EvadeTorpedo`, `EvadePlane`, `HuntSubmarineAs122` | 20 | done |
| `chara_cont` (`0x401000`), the moves | `UpdateBattle`, `MoveUnit`, `SteerUnit`, `UpdateParkedPlane` | 17 | done |
| `cont_pos_of_take_down` (`0x417530`), approaches | `UpdateLanding` | 13 | done |
| `draw_cmbt_area` (`0x40DB50`) and the effects' drawing (`0x40C7A0`, `0x40CDD0`), what the player sees | `DrawBattleArea`, `UpdateUpperEffects`, `UpdateLowerEffects` | 19 | done |
| `set_pos_of_attack_FT` (`0x414F80`) | `SetFighterAttackDestination` | 10 | done |
| `0x415A10` (attackers' attack) | `SetAttackerAttackDestination` | 9 | done |
| `set_pos_of_dynmc` (`0x4149F0`), formations | `SetDynamicDestination` | 8 | done |
| `0x418230` (detection) | `Detect` and `EyeOf` | 8 | done |
| `0x415430` (attackers' emergency moves) | `SetAttackerEmergencyDestination` | 6 | done |
| `set_frmtn_of_ships` (`0x417080`) | `SetShipFormation` | 3 | done |
| `set_pos_of_take_down` (`0x4172C0`) | `SetLandingDestination` | 5 | done |
| `0x415E20`, `0x417EA0`, `cont_unit_effect` (`0x41AEB0`) | | 2 each | done |
| the sound's position (`0x4320C0`) | `PlaySoundEffect` (`EyeOf`) | 4 | done |
| `set_cpu_route` (`0x42DA80`), `set_cpu_route2` (`0x42ED30`), run natively | `PlanComputerRoute`, `SetCpuRoute2`, `TakeDetour` | 19 each | done, natively |
| `cpu_strtgy` (`0x404E30`) | `PlanComputerStrategy` (ComputerStrategy.cs: `HeadingOf`, and the distances and directions above) | 85 | done |

The list, one site per line, comes from a scan of the disassembly: each `fsin`, `fcos` and `fpatan`, followed through
the register stack to the instruction that takes it.

The cost, measured with `BattleBenchmarks` (`Tick` and `TickKeepingX87Precision`, the same 1,500 ticks of a battle):
a single-player tick takes about 2.1 times what it takes with NSPW NET's doubles, up from 1.7 times when only the
turns and the aim kept the x87's precision. Network games compute with doubles and are unchanged. The computer
player's sites cost nothing measurable: they run once per frame for one fleet, and `Frame`, a whole frame at the normal
speed, stays within its noise.

## The emulator

The tests run 1.22's computer player itself, translated to C# (`OpenNspw.Singleplayer`), on Enzan, and compare the
port's rewrites with it bit for bit (`ComputerPlayerTests`). Enzan computed with doubles, the port's `sin`, `cos` and
`atan2`, so the originals rounded twice as the rewrites did. Its x87 now keeps 80 bits where 1.22's does:

- A register of its stack is an `FpuRegister`: a double, and a 64-bit mantissa when it holds more than the double, as
  after `fsin`, `fcos` and `fpatan`. Every other result is rounded to 53 bits, as under 1.22's control word.
- `Fpu.Extended`, an `IExtendedArithmetic`, gives `fsin`, `fcos` and `fpatan` to 64 bits, and the `fmul`, `fdiv`,
  `fadd`, `fsub` and `fcom` that take such a register, rounded once. Registers that hold doubles keep their own
  arithmetic, as fast as before. `fst` stores the double.
- `X87Arithmetic` is the port's: `X87`, whose `Multiply`, `Add`, `Divide` and `Compare` take two registers of 64 bits.
  `RunEmulated` gives it to the emulator by the same thread flag as the native code's, so that the original and its
  rewrite compute alike; without the flag the emulator keeps NSPW NET's doubles.
- An `fsin`, `fcos` or `fpatan` of a register that keeps 64 bits, or `__ftol` of one, throws: 1.22 has none.

`ComputerPlayerTests` compare the strategy and the routes under the game's rule, as its frames run them, so that they
check every converted site of `PlanComputerStrategy`, `PlanComputerRoute` and `SetCpuRoute2` against 1.22's machine code.
`DoublesAreNotCpuStrtgyAsTheX87Computes` shows that they see the last bits: the strategy with NSPW NET's doubles parts
from the emulated original in scenario 101. The routes' points do not
change with the last bits in the scenarios tried; they decide only which way a ship goes.

## What is left

**Verify**: every trace replayed (316 now, 8 to 10 hours a pass). With the moves and the computer player converted, only
s6/303, s1/2, s1/209 and s1/304 have been replayed so far.

The replay compares doubles within a millionth ([Verification.md](Verification.md)), so a last bit shows only where a
decision rests on it.

## The processor
`fsin`, `fcos` and `fpatan` are not correctly rounded, and Intel's and AMD's processors are known to differ in their last
bits. So 1.22 itself can play differently on another processor, and the traces are 1.22's on the processor that recorded
them, an Intel one. `X87` is Intel's schedule, in software, so the port plays the same on every platform, and as 1.22
plays on an Intel processor.
