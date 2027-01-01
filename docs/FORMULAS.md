# Formulas

Give each family one file in the [simulation](../Assets/Scripts/Simulation). Put pure functions with real units in the
shared partial class `Laws` so rules, forecasts, pictures and sound use the same calculation. Use
[BattleMath](../Assets/Scripts/Simulation/BattleMath.cs) for deterministic arithmetic. Read current coefficients
in the linked code. Measurements, fitted examples and trial results describe the cited study or build.

- Keep real inputs and their sources with the equipment in `VehicleLibrary.cs` and `InfantryKit.cs`.
- Take the simplest law that fits the data. Apply any scale for play or legibility to the whole family.
- Where no research fits, measure games, frames or recordings, and name that as the source.
- A source is a document somebody else can open: author, year, page or table. Check the number in it.
- One law per commit: old against new in a table, all rule checks green, paired games if play changes.
- Explosions keep the game's own sizes. `BlastCharge` in `Combat.cs` has one entry per round, and the rules, the
  preview, the picture and the sound ask that entry. The game needs no research into explosives.

## Scales

| Family | Game to reality | Why |
| --- | --- | --- |
| Infantry weapons, sight and hearing, distance | 1 : 4, [`Person.FootScale`](../Assets/Scripts/Simulation/Combat.cs) | On the 1,280 × 1,024 m [field](../Assets/Scripts/Simulation/Battlefield.cs), rifle reach (125 m) and [daylight sight of a standing soldier](#sight) (130.9 m) both fall short of the nearest town centre from the first yard (181 m on [Foundry](../Assets/Resources/Field/Foundry.json), 219 m on [Red Salt](../Assets/Resources/Field/RedSalt.json), straight to the surveyed point). |
| Vehicle guns and guided missiles, distance | 1 : 10, [`VehicleLibrary.RangeScale`](../Assets/Scripts/Simulation/VehicleLibrary.cs) | Tank guns reach 300 m and missile carriers 800 m. The two opposing starting yards are 1,048 m apart on Foundry and 1,284 m on Red Salt. |
| Trophy interception | 1 : 10 | [Kyle Mizokami, Popular Mechanics, 22 April 2016, paragraph after the Rafael video](https://www.popularmechanics.com/military/weapons/a20503/army-marines-killer-tank-defense-system/) reports stops as close as 10 m from the tank. We use that near example as a game reference. `VehicleCrew.TrophyRange` divides it by `VehicleLibrary.RangeScale` once, giving 1 map metre before the plate. |
| Indirect fire dispersion | game metres | Apply the vehicle 1 : 10 scale once when translating a reference distance to the map. Evaluate spread at map range and use it directly. Each gun keeps its existing minimum and maximum reach. |
| Helicopter speed | 1 : 1.9, the scale of everything that drives | `VehicleLibrary.FlightSpeed`, cruise speed times `Laws.DriveScale`. The Apache flies 40 m/s. Near 40 kt it is slow flight: hovering, turning on the spot, coming in to land. Gun and guided ranges use the vehicle scale above. |
| Bodies, doors, houses, grenade throws | 1 : 1 | |
| How long a sound is on its way | 1 : 1 on map metres, 343 m/s | `FieldAudio.TravelDelay` divides the drawn distance by the speed of sound. How loud it is still goes by `Person.FootScale`, so a gun heard as if from 400 m arrives after the .3 s of 100 m |
| The Reaper's circle | 52 km/h, about 1 : 7 | One turn of 240 m radius while it is on station, 105 s (`AirView.OrbitSpeed`). About 370 km/h in reality. Picture only |
| Fighting positions | Five yards × 0.9144 = 4.572 m between men, compressed when the frontage is short or shared | [FM 7-10, Organization of the Squad Defense Area](https://ww2combatengineers.com/wp-content/uploads/docs/FieldManualsWWII/FM%207-10%20%28%20Infantry%20Field%20Manual%2C%20Rifle%20Company%2C%20Rifle%20Regiment%20%29.pdf#page=148), “Individuals are placed at least five yards apart.” `Skirmish.FightingInterval`. Two intervals for automatic occupation is a gameplay choice. |
| Earth beside a trench | 9 % of what is dug out lies on the two banks | The profile of `Battlefield.Deformation`: .22 of 2.38 m³ a metre. All of it counts as [digging](#laws-in-use), the rest is not drawn |
| Heights: hills, walls, aerials | 1 : 1 | They are drawn true. A law that takes a height and a distance along the ground scales the distance alone, as `Laws.Hill` does. [Hearing](#hearing) and rifles at a scout drone do the same (`Person.SkyWay`): a drone 40 m overhead is 40 m away, not 160 |
| Aiming, firing, running, falling, speech and response, time | 1 : 1 | |
| Bleeding and treatment, time | [`WoundClock`](../Assets/Scripts/Simulation/Laws.Wounds.cs) | [Reach and survival at four speeds](#wounds-and-first-aid) |
| How a house burns, time | 1 : 60, a minute takes a second | One clock for how its fire grows, spreads, burns out, is put out and brings the house down: `BlazeClock` in `Laws.Burning.cs`. At 1 : 480 a farmhouse would be gone in nine seconds, at 1 : 15 it would burn for five minutes |
| Time for digging, building, loading and deliveries | 1 : 480, an hour takes 7.5 s | One factor for all work, `WorkClock` in `Laws.Work.cs`, set so that an excavator and its driver finish a bunker in three minutes. Digging, building, repairs, roadblocks, camouflage nets, truckloads and the first delivery truck follow it, the rest is still set by eye |
| Driving speed | [`DriveScale`](../Assets/Scripts/Simulation/Laws.Drive.cs) | One scale for fighting and transport vehicles, calibrated off road. Pull and braking use real time. See [Driving](#driving) for foot movement. Mobile artillery keeps its own ranges. |

## Enemy force size

After the opening deliveries a computer with share `s` waits `round(fleet interval / s)` seconds between convoys.
The share also affects starting squads where the mode allows it. Human armies and Veteran use the full allowance.
Both sides start with identical stores and recruits in every mode.

### Default Town Control refit

On `9c2f977f1b`, play Houses to 2,400 points on Foundry and Red Salt.
Cycle Union–China, China–Union, Free Towns–Frontier and Frontier–Free Towns
over seeds 11401–11440 on each map. Play each start from both seats.
For each rate, average the two seat results per map and seed, then take
the mean and one standard error across the 80 pairs. For changes, subtract
the 70% result on each pair first. All games finished. Quiet means a gap
over 240 seconds in the middle third under the activity rule below.

| Enemy share | Foundry wins | Red Salt wins | Player wins | Paired change, points | Quiet games |
| --- | ---: | ---: | ---: | ---: | ---: |
| Easy 31% | 75/80 | 71/80 | 146/160 (91.3% ± 2.3) | — | 8/160 |
| Regular 70% | 43/80 | 24/80 | 67/160 (41.9% ± 3.9) | — | 2/160 |
| Regular 56% | 63/80 | 40/80 | 103/160 (64.4% ± 4.0) | +22.5 ± 4.9 | 2/160 |
| Regular 60% | 56/80 | 33/80 | 89/160 (55.6% ± 4.3) | +13.8 ± 4.8 | 5/160 |
| Regular 64% | 47/80 | 25/80 | 72/160 (45.0% ± 4.1) | +3.1 ± 4.6 | 4/160 |
| Regular 62% | 61/80 | 34/80 | 95/160 (59.4% ± 4.1) | +17.5 ± 4.2 | 4/160 |
| **Regular 63%** | 48/80 | 33/80 | **81/160 (50.6% ± 4.3)** | +8.8 ± 5.0 | 4/160 |

The win expectancy fit below on 56%, 60%, 64% and 70% predicted 62.05%
for 52.5% player wins. At 62% the player won too often, so we tested the midpoint
to 64%. **63%** was the only measured share inside 48–55% with at most 16
quiet games. Keep one Regular share across modes. Easy and Veteran stay
at 31% and 100%. These starts calibrate the default only. Red Salt remains
harder and the paired gain is under two standard errors.

### Earlier fits

At the 2,400-point default on `e0a5aad9b`, the scripted Houses player won
132, 122, 115, 108 and 106 of 160 games against Regular at 46%, 52%, 58%, 64%
and 70% respectively. The lead chose **70%** even though **66 ± 4%** player
wins just missed the 45–65% target. Houses won 59/80 on Foundry and 47/80 on
Red Salt. Eight games had a gap over four minutes in the middle third.
The error is one standard error across seeds 11401–11440, each played from
both seats on both maps. Only the force share changed.

The Houses player buys rifle squads and holds the three nearest towns, starting with
the closest. It reviews reports every ten seconds and issues at most one order every
two seconds. Town Control to 4,500 on Foundry and Red Salt, both seats, four armies,
seeds 9701–9708 gave these wins out of 32. The repeat used the same starts after changes
to the game, including the lower Rebel tank price.

| Enemy share | 26% | 30% | 40% | 50% | 60% | 70% |
| --- | --- | --- | --- | --- | --- | --- |
| First run, `539278357` | — | 31 | 24 | 18 | 13 | 11 |
| Repeat, `5296819cb` | — | 31 | 22 | 15 | 12 | 9 |
| Ground and armour, `ac982ae7f` | 32 | 27 | 22 | 11 | 8 | 7 |

Fit the US Chess win expectancy `p = 1 / (1 + 10^(−D/400))` by binomial maximum
likelihood. The player advantage `D = a + b × (1 − s)` gives the inverse
`s = 1 − (400 × log10(p/(1 − p)) − a) / b`. Stay within the measured range.
Aim five points above Easy’s 80% minimum and halfway through Regular’s 45–60% range.

| Run | a | b | Share for 85% wins | Share for 52.5% wins |
| --- | --- | --- | --- | --- |
| First | −579.61 | 1351.84 | 34.83% | 55.84% |
| Repeat | −645.06 | 1392.59 | 32.04% | 52.43% |
| Ground and armour | −838.23 | 1653.45 | 31.08% | 48.25% |

Round each estimate to the nearest percentage point and check it on fresh starts.
On `5296819cb` the first fit gave Houses 138/160 wins on Easy and 61/160 on Regular.
At 35% on Easy, only 59 of 80 Red Salt games were wins. At 56% on Regular, the
overall win rate fell below 45%. The repeat fit gave 32% and 52% after rounding.
Both met the overall targets on that revision. Veteran stays at full force.

| Player wins | Foundry | Red Salt | Both maps | Standard error | Games with a gap over 4 min |
| --- | --- | --- | --- | --- | --- |
| Easy | 80/80 | 74/80 | 154/160 | 1.48 points | 44 |
| Regular | 57/80 | 29/80 | 86/160 | 3.75 points | 58 |
| Veteran | 0/80 | 0/80 | 0/160 | No wins observed | 1 |

Errors are percentage points across 80 paired means, one per map and seed.
Seeds 10401–10440 tested the first fit and Veteran, 10601–10640 tested Regular
at 52% and 10701–10740 tested Easy at 32%. All games finished. All five tested
shares had gaps in the fighting.

### Repeating the fit

On `ac982ae7f` the Easy estimate fell below 30%, so the six-point fit above
includes a trial at 26%. On 10801–10840 the rounded 31% and 48% shares gave
139 and 64 wins in 160 games. Regular was too hard. The existing 32% and 52%
shares on those same starts gave 134 and 68 wins. Fitting all four settings
gives `D = −1012.92 + 1911.47 × (1 − s)`, or 31.24% for Easy and 46.10% for
Regular. That fit rounded to 31% and 46%. Veteran still gets 100%.

From a Holdfast checkout, run the following command with the assigned simulation
machines. It syncs the checkout, builds a temporary copy and leaves the game alone.
With one machine, give only its name.

```sh
HF_REPO="$PWD" bash /tmp/hl/storm/holdfast-help-10-plain.sh fit holdfast-farm-22 holdfast-farm-11 holdfast-farm-9
```

Put a commit after `fit` (default `HEAD`). The runner reads its rules and joints
and writes one `report.html`. Keep a passing number. In 160 Houses games with
the same doors and paired seats, refit Easy below 128 wins or Regular outside
72–96. Flag Veteran above 24 and keep it at full strength. Keep both clocks.
Refit attacker stores outside 40–60 wins per 100 on either map. Try the nearest
hundred and its neighbours, require both maps to pass twice and prefer the
smallest departure from 50% on the worse map. Keep 4,500 for two armies.
Refit the common share if a three- or four-army median leaves 35–39 minutes
on either map. Keep open games in the counts. Flag Easy or Regular above
10% of games with over 240 seconds in the middle third without enemy fire
(excluding air defence) or a challenge to a held block. Lulls, deaths and
Conquest finishes within an hour are reported separately. The clock trials
below record the earlier fit.

Conquest has no clock. At least 14 of 16 battles should be over within an hour
with two armies, and within two hours with three armies or two against two. Four
armies have no mark. It is a long mode, and its share is reported as measured.
Measured on `1d7d05a1e` with computers on every side, both maps, every battle from
its own start:

| Over within | Battles | 1 hour | 2 hours | 3 hours |
| --- | ---: | ---: | ---: | ---: |
| Two armies | 96 | 90 ± 3 % | not played | not played |
| Two against two | 48 | 67 ± 7 % | 92 ± 4 % | not played |
| Three armies | 96 | 56 ± 5 % | 91 ± 3 % | not played |
| Four armies | 96, the third hour 48 | 36 ± 5 % | 76 ± 4 % | 83 ± 5 % |

More armies take longer mainly because more headquarters have to fall one after
another. Give every battle its own start: with one start for a whole series, that
start decides most of the winners.

### Timed battles

The following measurements predate the common opening stock. Breakthrough no longer gives the attacker extra supplies.

Use the same win expectancy with attacker advantage `D = a + b × x`. The even
setting is `x = −a/b`. Fit each mode separately. A minute in Holdout changes all
three pickup windows. In Breakthrough extra stores let the attackers buy help
before their first crossing. Add them to the chosen starting supplies before
applying the computer’s share. Keep the defender’s allowance and the number of
squads unchanged.

Use two Veteran commanders on both maps. As in `even.sh`, rotate the four
armies by seed and give both sides the same extra 0–120 supplies and 0–12 people
for each start. These are test loads. Use 7001–7040 for each setting.
The first Holdout estimate of 21 minutes gave 100 wins in 160 games on
7201–7280. Add those seeds at all five times and check on 7601–7680.
Breakthrough uses 7201–7280 for its check. Set `TIMED_SEED` for another check.
Round to a minute or a hundred supplies. The overall attacker win rate plus and
minus one standard error must lie inside 40–60%. If a curve misses its target over the whole tested
range, the runner reports the miss and checks the current rules.

| Mode | Values of x | Attacker wins | a | b | Estimate at 50% | Setting |
| --- | --- | --- | --- | --- | --- | --- |
| Holdout, minutes | 9, 12, 15, 18, 21 | 65, 99, 110, 133, 137 of 240 | −300.91 | 17.791018 | 16.91 | 17 min, 20 since the [checks below](#timed-attackers-by-map) |
| Breakthrough, extra supplies | 300, 600, 900, 1,200, 1,500 | 22, 35, 33, 36, 41 of 80 | −164.73 | 0.117443 | 1,402.64 | 1,400 |

In that test with 100 starting supplies at full strength, Alder had 1,500 and
Thorn had 100 in Breakthrough. Both start with one field truck. Over a full
15 minutes a clear, unupgraded route delivers 20 loads of at least 120 each.
That gives 3,900 against 2,500 before spare seats bring more supplies.
An early crossing, a blocked lane or a fleet upgrade changes the total.
In the 160 Breakthrough checks the attacker averaged 18.24 deliveries and
the defender 15.10. Including starting supplies and the shared test load,
they received 3,830 and 2,117 supplies on average.

## Indirect fire dispersion

[`Skirmish.Barrage`](../Assets/Scripts/Simulation/Mortars.cs) takes the equipment's legal map range,
whether the point is known and the number of observed corrections. [The distribution](../Assets/Scripts/Simulation/Laws.Barrage.cs)
uses game settings for all families. It makes no claim about the accuracy of a real gun.

Each mission draws one common two-axis offset. Its mean squared length matches the previous
uniform radial multiplier from 0.7 to 1.5. Each round draws independent normal errors along
and across the line. Observation reduces the common error of a mobile tube to 35% of what
remains and switches to its corrected scatter. The foot mortar estimates the residual after
spotting at one metre per axis. Guided rockets aim at one point. Other rockets cross lanes
in two rows, with scatter about each intended point.

Add the common and individual variances on each axis. A [normal distribution's median absolute
deviation](https://www.itl.nist.gov/div898/software/dataplot/refman2/auxillar/mad.htm) gives
one-axis probable error of 0.67449 times the resulting standard deviation. The 90% ellipse
uses [two degrees of freedom](https://www.itl.nist.gov/div898/handbook/eda/section3/eda3674.htm),
so its radii are 2.145966 times those deviations. The warning adds half the sweep diagonal
to the longer radius before applying the existing cover and safety rules.
The contour describes individual rounds across missions. A whole volley shares its initial offset.

[The commander](../Assets/Scripts/Simulation/Batteries.cs) and buyer use the crew's fire plan.
An explicit aim or an original map building is a known point. A reported gun port in a field
work alone does not fix the range. An unobserved mortar retries once at an unknown point.
A seen round permits correction, then fire for effect. Mobile tubes can only use corrections
from rounds already down. Rockets keep their assigned lanes.

The forecast adds the order, setup and flight times to travel. A purchase also waits for
supply and training. For each squad with a clear view on the starting survey, use the most
reliable reported observer. Apply the report retention law to the margin inside his sight
radius at the first impact. A sentry waiting with no march, pending order or reported fire
uses the same retention as a held post. Multiply the squads' chances of losing sight to estimate the
chance that nobody can correct the aim. An aircraft on station through impact can observe too.
If the last report would expire before a newly bought gun can fire, only the cases where
someone can renew it count towards the bid. This applies to rockets even though watching
does not change their aim.

Average the existing hit probabilities along 128 fixed sample paths, independent of battle
randomness. Each person counts once. A vehicle counts by its expected share of hull lost.
The forecast approximates dives, pressure and terrain from the original survey. It cannot
predict a later order, new smoke, a blocked dive or a radio queue. The firing crew still checks
each burst at the time it lands.

## Town Control length

At 4,500 points the five towns together paid a mean 211, 201 and 214 points
per minute in battles with two, three and four armies. Use 200 for the scale.
At 60% of that income a two-army winner takes 37½ minutes to earn 4,500.
For any preset `P`, multiply its length `P / (200 × 0.60)` by the expected
winning rate with `n` armies. The common rate cancels.

`goal = P × (60 − 14 × (n − 2)) / 60`

Estimate the rate at the intended finish. In the 4,500-point games, take
the median leading score after 37 minutes, using the final score if the game
ended sooner. With three and four armies this gave 3,664.5 and 2,322 points,
or 99.04 and 62.76 points per minute. Write `s = 100 × rate / 200` and
`x = n − 2`. The least-squares drop through the fixed two-army share is
`Σ x(60 − s) / Σ x² = 13.54` percentage points per extra army. Round once to
14. The lobby and saves keep the preset. Victory, the forecast and the
commander all read the resulting goal. Replay the starts because a changed
forecast can change which guards the commander keeps.

Run `HF_REPO="$PWD" bash /tmp/hl/storm/holdfast-help-10-plain.sh goals holdfast-farm-{1,2,4,9,11,22}`
from the checkout with the assigned boxes. Source for the table is paired
Veteran games on `fce1ef219`, with the vehicle joints checked against its
models. Each row uses all orders of distinct countries on seeds 17, 43 and
79, plus 121, 157 and 193 for two armies. Seed 17 uses the regular opening.
On other seeds draw 0–120 supplies and 0–12 people in that order from
`System.Random(seed)` and give every army the same addition.

Minutes are medians ± one bootstrap standard error over country orders
(2,000 resamples, seed 17). Each row has 72 paired starts. Wins at the new
goal run southwest, northeast, northwest, southeast. Lulls count games with
over 240 seconds in the middle third without fire or a challenge for a held
block. The first count is for the whole map, the second for at least one
army silent that long.

| Armies | Map | At 4,500 | Goal | At new goal | Wins by corner | Lulls (map / any army) |
| ---: | --- | ---: | ---: | ---: | --- | ---: |
| 2 | Foundry | 36.04 ± 0.73 | 4,500 | 36.04 ± 0.73 | 40/32 | 1 / 9 |
| 2 | Red Salt | 37.46 ± 0.40 | 4,500 | 37.46 ± 0.40 | 29/43 | 4 / 15 |
| 3 | Foundry | 46.28 ± 1.74 | 3,450 | 37.68 ± 0.84 | 54/11/7 | 0 / 6 |
| 3 | Red Salt | 40.60 ± 2.21 | 3,450 | 30.09 ± 1.45 | 62/9/1 | 0 / 14 |
| 4 | Foundry | 66.64 ± 0.91 | 2,400 | 37.77 ± 0.91 | 23/11/6/32 | 0 / 6 |
| 4 | Red Salt | 69.18 ± 1.42 | 2,400 | 39.17 ± 0.68 | 16/21/17/18 | 0 / 14 |

Every game ended. All 144 two-army final states matched. A trial with a
15-point drop gave 36.96 and 29.48 minutes with three armies, 34.22 and 36.79
with four. With the fitted drop the pooled medians are 36.53, 35.38 and
38.26 minutes. Two Red Salt medians miss the 35–39 minute range. Four armies
ran ten seconds over. With three, the southwest seat won all 24 starts on
seed 79 in a median 26.22 minutes.

The three-army score windows in the original games do not overlap. At minute
35 the median leader on Red Salt already had 3,915 points. At minute 39 the
median on Foundry was 3,562. The winners took similar shares (50.3% and
50.9%), but median total income was 220 and 183 points per minute. Repeat
the same starts after the commander changes how it chooses an opponent.

## Fallujah survey

Map data © OpenStreetMap contributors, Microsoft. [OpenStreetMap](https://www.openstreetmap.org/copyright)
supplies road centrelines, worship sites, bridge courses, banks and islands.
[Microsoft Global ML Building Footprints](https://github.com/microsoft/GlobalMLBuildingFootprints)
supplies the outlines. Both sources use ODbL 1.0. The derived map data is public in this repository under the same license, as the texture credits say.

[The bake](../Art/fallujah.py) takes longitude and latitude relative to 43.766° E, 33.3535° N,
using 111320 cos(33.3535°) and 110900 metres per degree respectively. Subtract the southwest corner
of the selected rectangle. The playable frame is `--frame -1010 -1329 14 -305`, 1,024 m square.
That moves the origin by (688, 416) m from the original 2,560 × 2,048 m survey without moving
either bridge. The far land uses squares one quarter of the frame height on each side.
Houses outside the frame belong to the picture only (`FallujahAround`). Include every footprint over
6 m² with its centre in the frame, simplify by at most 25 cm and keep the house where an assumed
street width overlaps it. Record ground use at metre cell centres.

The heights come from [Copernicus GLO-30](https://doi.org/10.5270/ESA-c5d3d65), the
[N33 E043 GeoTIFF](https://copernicus-dem-30m.s3.amazonaws.com/Copernicus_DSM_COG_10_N33_00_E043_00_DEM/Copernicus_DSM_COG_10_N33_00_E043_00_DEM.tif)
from the 2021 release. Put the tile beside the survey inputs. It measures the surface, including
buildings and trees. `relief` samples its one-arcsecond grid at the tagged posts, fills water
from the nearest dry land before filtering, removes isolated peaks with a 3×3 opening and
smooths with a one-post Gaussian. The median river elevation is 40.5 m. Bilinear interpolation
gives the estimated landform every metre in play and every four metres beyond the border.
Individual floor heights and banks cannot be resolved from those satellite measurements.

`grade` levels connected foundations and parking patches and blends their shoulders into the
streets. Cut and fill use the same 6% street grade as Foundry. The bridge approaches share
the deck datum of 0 m. At the OSM shoreline `RiverCrossings` cuts the final 1:3 bank in a
9 m strip, then the shelf and bed. The 3 m clearance above water and 5 m channel depth are
layout assumptions. Unknown pier spacing divides each crossing evenly
into lengths no longer than the game's 18 m field bridge. Road class sets typical width (4.5 m service,
6 m residential, 10–22 m arterial). One-way carriageways take half that width, including the
roundabout at the Old Bridge. Yard walls leave 1.4 m for the kerb and paving shown by the ground shader.
The layout draws one to three storeys with more upper floors near
broad streets. Entrances, shop use, fences, gates, rooms and the open spaces chosen for play are inferred.

**Yards.** No wall or gate comes from the survey. `plots` cuts each block with straight lines square to its houses,
along the back or the side of an outline, the longest line free of houses first. That gives the wall down the middle of a
block that two rows share, as aerial photographs of the city show. Outlines under 35 m² count as sheds of the house beside
them, and a house alone walls in at most 9 m of ground on each side. The weights of a cut and these two sizes are set by eye.
`open_pockets` puts a gate 2.9 m wide where ground on both sides takes a man, nearest to a front door, until every yard leads to
the street. Alleys too narrow for one stay open where the shortest way out of a door runs. It works on the route grid without
walls and props, stored in `Art/FallujahClosed.png`; make that again when the houses change. `clear_ways` then takes
away any tree, pole or stall that stands in the only way out of a front door. `FieldChecks.YardWalls` checks the result in the game.

**Market streets.** Cars and stalls stand along the streets of 10 m and more, as densely as shops line them. `trade` in `Art/city_streets.py` measures for each metre of kerb
what share of the 30 m either way has a shop front behind it. Before an unbroken row 85 % of the kerb is taken, the most that lets a driver still find a place
([Shoup 2006 and the Bureau of Public Roads 1956, 85 to 90 %, in Millard-Ball et al. 2014](https://www.cmu.edu/traffic21/pdfs/millard-ball_weinberger_hampshire_2014_assessing_the_impacts_sfpark-compressed.pdf)).
It is a rule for good streets in America; no count of kerbs in Fallujah was found. The lane for two vehicles, junctions, doors and gates stay free. **By eye** after photographs: the 30 m, how many places are
stalls and how many cars, that like goods stand together, and which goods there are.

**Holes.** A round that breaks through opens 1.44 m of the deck it lands on, as on every other roof (`Structure.WallHit`). The next one
through the hole opens the deck below. A wall opens where its own face was struck, also when it stands back from the edge of
the outline. A house without a stair to the roof loses the roof below a quarter of its strength (`Structure.BrokenOff`, picture and
shots alike). `FieldChecks.CityHoles` checks it.

The bake reports median relative luminance from the ground atlas after sRGB decoding,
using 0.2126 R + 0.7152 G + 0.0722 B. The ground reflectance for exposure is 0.464
in the bridge frame and 0.486 in the larger frame. Tints, noise and the turbid green
on the printed map are art direction.

## Houses at three levels

On `fa6ac1bed` with the aircraft joints, keep the same Houses orders and doors,
both seats and seeds 11401–11440. Each map has 80 starts per level. Errors
use paired seats. Quiet counts games with over 240 seconds
without enemy fire or a challenge to a held block in the middle third.

| Enemy share | Foundry wins | Red Salt wins | Both | Quiet, Foundry / Red Salt |
| --- | ---: | ---: | ---: | ---: |
| Easy 31% | 74 (92.5% ± 2.9) | 74 (92.5% ± 2.9) | 148/160 (92.5% ± 2.0) | 30 / 27 |
| Regular 46% | 30 (37.5% ± 5.6) | 50 (62.5% ± 5.9) | 80/160 (50% ± 4.3) | 27 / 10 |
| Veteran 100% | 0 | 0 | 0/160 | 0 / 0 |

All 480 ended. The three pooled rates meet their targets. Regular differs
by 25 percentage points between maps. Both lower levels exceed the quiet
limit of 16 games out of 160.

### Timed attackers by map

Both sides start with the same supplies. Holdout lasts 20 minutes. In Breakthrough
the attackers open with three squads against two. Until `778c8f44b9` they had 1,400
extra stores instead, and the Breakthrough checks in the table of laws are from then.

Holdout attackers had 300 extra stores until `00e8a98b9`. Remeasure when the
rules or the commander change: two Veteran commanders, all 12 ordered pairs of
armies, 144 starts on each map from 60001 and 144 from 70001, the same starts
with and without the 300 (`bda253f1e`).

| Holdout attackers win | Foundry | Red Salt | Both |
| --- | ---: | ---: | ---: |
| +300, 60001–60288 | 99/144 | 83/144 | 63.2% ± 2.8 |
| +300, 70001–70288 | 82/144 | 78/144 | 55.6% ± 2.9 |
| Same supplies, 60001–60288 | 86/144 (59.7% ± 4.1) | 78/144 (54.2% ± 4.2) | 56.9% ± 2.9 |
| Same supplies, 70001–70288 | 71/144 (49.3% ± 4.2) | 78/144 (54.2% ± 4.2) | 51.7% ± 2.9 |
| Same supplies, all | 157/288 (54.5% ± 2.9) | 156/288 (54.2% ± 2.9) | 54.3% ± 2.1 |
| Change, paired | −8.3 ± 3.1 | −1.7 ± 3.4 | −5.0 ± 2.3 |

Even without extra stores the attackers’ advantage is no longer negative
(`D` = +30), so the formula asks for none. Defenders get no extra stores either.
Against an Easy defender the full-strength attacker won 144 of 144 (72 starts
on each map from 60001), against Regular 143 of 144, against Veteran 84 of 144.
It lost 5.6, 6.1 and 24.4 people a battle.

The 300 came from this fit. On `c05000057`, test 0, 700, 1,400 and 2,100 extra supplies at 20 minutes.
With the [same opening loads and countries](#timed-battles) on 7001–7040,
attackers won 20, 31, 36 and 38 of 40 on Foundry and 15, 27, 31 and 31 on
Red Salt. Fit the [same curve](#timed-battles) near the target on 7001–7100,
counting each start once per amount.

| Extra stores | 0 | 100 | 200 | 300 | 400 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Foundry wins in 100 | 47 | 52 | 49 | 54 | 61 |
| Red Salt wins in 100 | 32 | 37 | 39 | 35 | 49 |

`D = −75.23 + 0.218142 × extra stores` gave 50% at 344.86, rounded to 300.
Require 40–60 Veteran attacker wins in 100 starts on **each** map. With 200
extra, Red Salt fell to 37 in the second check. With 400, Foundry reached
66 in the first. At 300 both checks passed. On `c557ee210` with those
defaults, all 400 Holdout final state hashes, 600 Breakthrough results
and 480 Houses results matched their trials.

| Rule | Seeds | Foundry wins | Red Salt wins | Both |
| --- | --- | ---: | ---: | ---: |
| Holdout, 17 min | 7601–7700 | 43 | 29 | 36% ± 3.4 |
| Holdout, 20 min | 7601–7700 | 48 | 35 | 41.5% ± 3.5 |
| Holdout, 20 min and +300 | 7601–7700 | 56 | 41 | 48.5% ± 3.5 |
| Holdout, 20 min and +300 | 8001–8100 | 55 | 43 | 49% ± 3.5 |
| Breakthrough, +1,400 | 7201–7300 | 45 | 49 | 47% ± 3.5 |

Timed errors are one binomial standard error in percentage points. The
Holdout median rose from 11 min 20 s to 13 min 20 s on both maps. The
32-minute trial took 21 min 20 s. At 20 minutes just 20 of 400 reached the
clock (8 on Foundry, 12 on Red Salt). Against Easy and Regular defenders
the full-strength attacker won every check at both timed defaults. No
middle third in those games was long enough for a four-minute gap.

### Winning Breakthrough: one exit, held like a street

The attackers win once they hold one exit of the gate while a route is open.
The exit follows the law of a town street: 20 s alone in it with two fit
soldiers, stopped by defenders, 20 + 20 s if the defenders own it. The older
rule counted two squads across the gate and ignored the defenders in the exits.
Both rules played the same 576 starts on each map with two Veteran commanders,
12 ordered pairs of armies and +1,400 stores (seeds from 73001 and 95001). The
first error is over the battles, the second over the 12 pairs.

| Attacker wins | Foundry | Red Salt |
| --- | --- | --- |
| Two squads across | 205/576 (36 % ± 2.0) | 328/576 (57 % ± 2.1) |
| One exit held | 267/576 (46 % ± 2.1 / 4.8) | 241/576 (42 % ± 2.1 / 5.6) |
| Change, paired | +10.8 ± 2.9 | −15.1 ± 2.7 |
| Won before minute 5, one exit held | 27 (4.7 %) | 3 (0.5 %) |

On the version with the new houses and roads (d834292ff) it is 167/384 on Foundry (43 % ± 2.5) and
164/384 on Red Salt (43 % ± 2.5), with 14 and 1 wins before minute 5.

## Laws in use

| What | Law | Source | Function | Who asks | Checked against |
| --- | --- | --- | --- | --- | --- |
| Enemy force size | [Win expectancy](#enemy-force-size) | [Glickman and Doan, 2026, §4.2, p. 10](https://www.glicko.net/ratings/rating.system.pdf#page=10) and Town Control trials | `MatchRules.SupplyFraction` | Convoy rate, opening strength | Four shares and 160 fresh games per level |
| Town Control length | Preset × expected share divided by the two-army share | [Veteran races](#town-control-length) | `Town.GoalFor` | Battle setup, lobby, forecast, commander, victory | 432 matched starts plus a trial at a quarter less per extra army |
| Timed attackers | [Even win expectancy](#timed-attackers-by-map) | [Glickman and Doan, 2026, §4.2, p. 10](https://www.glicko.net/ratings/rating.system.pdf#page=10) and two Veteran commanders | `MatchRules.OpeningSquads` | The attacker's third squad in Breakthrough. Holdout needs none | 576 Holdout and 200 Breakthrough checks |
| When a squad is inside the house under the pointer | The order by radio, the first man's walk (his start, then the pace a squad marches at without its closing up, over the way in level metres from `Routes.Ride`: a bank or rubble counts for as many as he would walk on the flat in that time), and the rest through the door one behind the other: (people − 1) ÷ (1.32 × (width − .3 m)) seconds, width at most 1.2 m, since a squad comes in file | Hydraulic model of the SFPE Handbook of Fire Protection Engineering: k ÷ 4a with k = 1.40, a = .266. The form is in [Knox 2021](https://drum.lib.umd.edu/bitstream/1903/27483/2/Knox_umd_0117N_21636.pdf), pp. 12–14. The k of a door and the 15 cm lost on each side are quoted from the Handbook without a copy to hand. **By eye:** the 1.2 m of a file | `Laws.WalkTime`, `Laws.DoorTime` in [Laws.Stride.cs](../Assets/Scripts/Simulation/Laws.Stride.cs), `Skirmish.LookForPointed` | The clock beside a house's name | 270 entries on three maps against the last man inside: 258 within 2 s or 10 %, the worst 3.5 s off. By squad of 54: gunners, medics and marksmen 54, infantry 49, raiders 47 |
| When a mortar's first bomb lands | The later of the order by radio and the crew being ready, then the tube turned by more than 3° (1.5 s + .075 s a degree), then the flight | The rules' own times | `Skirmish.FirstImpact`, `Skirmish.ShiftTicks` in [Mortars.cs](../Assets/Scripts/Simulation/Mortars.cs) | The clock at the aiming ring, and the crew itself for the turn | 198 missions of a foot mortar on three maps in four directions: within .1 s once set up, within 1.6 s from the march. A mortar carrier 26 of 27 |
| Climbing stairs indoors | Each degree costs a share of flat walking speed, fitted separately for ascent and descent | [Fujiyama and Tyler 2004](https://discovery.ucl.ac.uk/id/eprint/1243/1/2004_21.pdf), table 3, ages 25 to 60, in a hurry | [`Laws.Stairs`](../Assets/Scripts/Simulation/Laws.Stairs.cs) | Walking in a house, choosing a window | Their four stairs of 25 to 39 degrees within .04 m/s. [Van Roie et al. 2019](https://pmc.ncbi.nlm.nih.gov/articles/PMC6336282/), table 1, ages 20 to 40, as fast as they could with a tenth of their weight: .89 m/s over the ground on 39 degrees, ours .82 |
| How fast a vehicle goes and pulls | Scale both road and off-road speed by the same factor. Power at the wheels less rolling resistance sets acceleration | [Data and checks](#driving) | [`Laws.Pull`](../Assets/Scripts/Simulation/Laws.Drive.cs), `VehicleSpec.Speed`, `VehicleSpec.OffRoadSpeed` | Driving, planning a ride, repairs and guns, known fire, engine sound | Timed starts of the Abrams and the M113 family |
| How a turret or a gun mount turns | It gains speed at ω ÷ τ, holds its rate ω and brakes so that it stops on the mark. n ticks of braking cover a × dt² × n(n + 1) ÷ 2. A swing takes θ ÷ ω + τ, a short one 2 × √(θ ÷ a). The same for a barrel's height | [Turrets and where a crew looks](#turrets-and-where-a-crew-looks) | `Laws.Slew`, `Laws.SlewTime` in `Turret.cs` | Every turret, roof gun and barrel, how soon a crew can fire, the picture and the sound of the drive | [Battles before and after](#turrets-and-where-a-crew-looks) |
| How hard a driver brakes | 3.4 m/s², which nine out of ten drivers exceed when something unexpected stands in the road. In an emergency the grip of dry pavement, .8 g | [AASHTO, A Policy on Geometric Design, ch. 3, stopping sight distance](https://www.eng.mu.edu/drakopoa/courses/172/Proj1%20AutoCAD/GDHS%20Ch%203%20txt.pdf) | `VehicleLibrary.ServiceBrake`, `EmergencyBrake` | Every driver, the guns that stop to fire, loading | Published full stops: M113A3 4.9 m/s², Ural and KamAZ 3.8 |
| Direct hits and misses | Normal errors in two axes over visible area | [Inputs and tests](#where-a-direct-round-lands) | [`Laws.Pattern`](../Assets/Scripts/Simulation/Laws.Fire.cs), `ShotPath.cs` | Firing, purchases, stationary estimates | Rifle curve, RPG-7 panel, hull clearance, 240 paired starts |
| When a crew keeps back a round that bursts | While it can be expected to hurt more of ours than of theirs. Ours are all our people near the place, theirs are those the crew sees. Each counts with his chance of being hit, a vehicle as three men times the share of it the hit costs. Added up over a hit and twelve misses (high, low, left and right, each by a little, by half and by far), as often as the gun hits and misses at that range | No published number, a choice. Where the round lands and whom the burst reaches are the laws the shot itself follows | `Skirmish.KeepsShell` | Main and second guns, automatic cannon, rockets from helicopters. Asked before every burst, and again 0.6 s later. The machine guns go on firing | 4,550 rounds in 32 ordinary battles: 25 of our own hit, 21 expected with 128 misses, 18 with twelve, 15 with four. In 32 battles of Conquest shells hit .62 of our own a battle instead of 1.47 (−.84 ± .38) and as many of the enemy, 28.7 and 27.8. In 64 attacks on an idle company our own fire hits .39 instead of .75 (−.36 ± .15). Of 96 dug-in yards 30 fall within 45 minutes. Against an army without it: Town Control +9 ± 8 points, Conquest −1 ± 5 %, equal losses. One question takes .2 ms, about a hundred times a battle. At most two crews ask in one step, the next one step later: worst step .7 ms in eight battles |
| Direct fire cadence | Burst period, flight and reporting time, overlapping feed and barrel stops | [Rates of fire](#rates-of-fire) | `FireClock`, `Magazine`, `VehicleGun.CannonPeriod` | Firing, supply, road estimates, shot and reload cues | Full feeds and barrel changes, plus 240 paired games |
| Kinetic armour | Effective thickness and residual speed | [Plate and round inputs](#kinetic-rounds-and-armour) | `Laws.ThroughPlate`, `Shot.HullDamage` | Flight, reservations, purchases | Contact, rotation, distance and aspect |
| Kinetic ricochet | Forward reflection after a plate stop | [Collision geometry](#grazing-a-plate) | `Laws.Glance`, `Skirmish.Deflect` | Shot path, sparks and sound | Tilt, forward limit, six bores, penetration and hidden launch |
| How far a hit moves a hull | Mass × speed of the round at the plate ÷ mass of the hull, at the point it struck | [Hits, burning ammunition and wrecks](#hits-burning-ammunition-and-wrecks) | `Laws.Momentum`, `Laws.RecoilVelocity` | Hull springs and aerials, picture only | Every vehicle on level road |
| How far burning ammunition presses a hull down | Propellant aboard × gas speed ÷ mass of the hull | [Same section](#hits-burning-ammunition-and-wrecks) | `Laws.Press`, `FieldEffects.Thrust` | Hull springs of a wreck, picture only | Every vehicle with a gun |
| Vehicle recoil | Mount impulse limited by ground grip | [Data and estimates](#vehicle-recoil) | [`Laws.RecoilVelocity`](../Assets/Scripts/Simulation/Laws.Recoil.cs) | Hull springs and gun animation | Forward and broadside response, raised guns, independent BMP-3 barrels |
| Fighting team, tank and IFV supply prices | Mean peer price × √(own value per delivery / mean peer value per delivery). Other three armies equally weighted. Retain quotes within 15%, otherwise round to tens. | [Measured prices](#measured-prices) from recorded losses and deployments | `Profile.Measured` → `Profile.CostFor` | Shop, replacement, repair and commander | Historic calibration on `ecd837dc6` gave the T-62 350 and MT-LB 210. New measurements await the combined series. |
| Rifleman to gunner swap (supplies) | Solve Infantry L = 5 rifles + 1 gun and Gunners G = 3 rifles + 2 guns. The difference per post is (6G − 5L) / 7 rounded to 5 supplies. Subtract it on the reverse swap. | [National roster](ROSTER.md), in-game prices per job | `Profile.SwapGun` | Recruit, queue and refund | `RosterChecks.OwnKit`, all four armies |
| Digging by excavator | Hours = earth ÷ (bucket × 160 trips an hour in average soil × 1.15 for a quarter turn over a shallow cut × .95 full × 50 of 60 minutes × .92 in a trench × .80 from loose to firm) | [KSU CE 419, ch. 3.1](https://faculty.ksu.edu.sa/sites/default/files/3.CE419-Ch3.1.pdf#page=24), tables 3-2 to 3-5, p. 24–33. Buckets: HMEE-I and 3CX .17 m³, E195A .80, SY155W .58, sheets in [ROSTER.md](ROSTER.md#road-going-diggers) | `Laws.WorkSeconds`, `VehicleSpec.Bucket` | Rules, order preview, time left | U.S. and Rebels 18, Russia 86, China 62 m³ of firm ground an hour. In play that is 1.0, 4.8 and 3.5 m of trench a second |
| Digging by hand | Hours = earth ÷ .708 m³ (25 cubic feet) for each man at the face. An hourly figure counts his breaks, so digging alone never exhausts him | [FM 5-15, 1944](https://archive.org/details/FM515FieldFortifications1944), para. 22, p. 34: "between 20 and 30 cubic feet per hour" | `Laws.WorkSeconds` | Rules, order preview, time left | 3.4 man-hours a metre. [FM 5-34, 1976](https://archive.org/details/fm-5-34-engineer-field-data-1976), fig. 4-9, p. 91 gives 2.8 for an open fighting trench. In play 25 s a metre and man. Six dig 12 m in 51 s by the law, 57 s from the order with its radio call and the way there. An excavator from the base needed 117 s, nearly all of it its way |
| Open squad interval | 10 m. Each wing step goes half an interval back and √3/2 sideways. The sixth soldier covers the rear. | [FM 3-21.8 §3-8](https://www.marines.mil/Portals/1/Publications/FM%203-21.8%20%20The%20Infantry%20Rifle%20Platoon%20and%20Squad_3.pdf#page=8) gives the normal interval. For play, half the length of the move is available for forming up. Below the interval of a prepared line the file stays compact. | `Skirmish.TryWedge` | Preview and orders for a single healthy assault squad in full daylight with clear lanes. Retain the compact file for a short move, poor visibility, a casualty, contact, a directed front, a company, cover or a bottleneck. The whole march needs room for the widest wing on either side. `Taken` checks the strip against friendly destinations and parked hulls. | `CohesionChecks.OpenRun` checks the forecast on open and shared ground and the file depth during the run. |
| Near my place | Half a full rifle squad’s frontage, 6 × 10 m / 2 = 30 map metres including half an interval outside each flank. | Open squad interval above and the line roster. The half frontage is a gameplay choice. | `Skirmish.LocalReach`, `NearPlace` | One radius for both sides, independent of casualties and specialisation. How far a helper goes for a man of his own squad has no radius, see “Wounds and first aid”. | `BehaviorChecks.OwnManFirst` and the farm medic scene. |
| A step for the shot | Six body lengths on foot, 6 × `Person.BodyReach` (about 9 m), or two hull lengths for a vehicle. Whoever sees an enemy behind our own people, a hull or a bank waits 2 s, then takes the nearest spot with a view and a clear line. Still on his feet he takes it at once and lies down there, unless the one in the way is walking past or a dash would show more of him than lying (`Person.CanDash`). One of a squad at a time, 4 s between two. A launcher team goes round a corner to reported armour within "Near my place". An empty hull of ours blocks the line itself, not the ground where a miss may land. A crew whose gun can't get down to a man right beside the hull goes straight on or to such a place from which it can, and with no way out or on Hold a tracked one turns its front to him, over which the gun dips furthest. **By eye:** both distances and both waits | Body and hull sizes from their own rows | `Skirmish.StepPlace`, `StepForShot`, `HasShotFrom`, `LookPast`, `Person.TakeLocalStep` | Both sides, people and vehicles; never on Hold | `SuppressChecks.SteppingOut`, `CoverOutOfReach`; [step-for-the-shot.md](../Logs/fun/step-for-the-shot.md) |
| Waiting for one another | Sent with one click, from and to within 60 m of each other (the planner sets a formation up 30 m either side of the click). Whoever has 40 m less road to go than one who is still coming (straight to a common end until both have a road) halts, from 20 m at the next cover, and goes on when 20 m remain. A vehicle never halts for another: from 20 m it drives no faster than the other can, and half that once it has the whole 40 m or while the other hasn't got 10 m on in 5 s. Nor does it go more than 32 m out of its way round one of them that is only waiting its turn, until that one has stood half a minute. Medics, mortars and trucks keep half that behind the fighters. Whoever started ahead may stay as far ahead. Nobody waits for a unit that hasn't got 10 m on in a minute, nor for one whose way he blocks, nor on a run. An attack goes by its own plan. **By eye:** 40 m, the reach of the escort rule as well, the minute, the 5 s, the half and the half minute | None | `Section.KeepTogether`, `RoadUser.KeepWith` | Both sides, people and vehicles; the unit says "Waiting for the others" | Farm scenes of three, four and ten units meeting an enemy squad on the way, 20 starts each |
| A look at a reported enemy | A unit without an order goes at most half way to the nearest reported enemy it has a weapon against, and always as far as "Near my place": max(30 m, distance ÷ 2). To cover with a view, or to open ground against somebody who can’t hurt it much there. **By eye:** the half | Geometry: he never walks further towards them than they still are away | `Skirmish.WatchReach`, `StepToSee`, `LocalWatch` | Both sides; never on Hold, two guards stay on a held block | `CohesionChecks.ReportedBehindBank`, `ReportedContact`; [step-for-the-shot.md](../Logs/fun/step-for-the-shot.md) |
| Digging stations | Every fit man of the selected squads has his own stretch of the line, length ÷ 1.52 m of them at most (5 ft × .3048 m/ft, rounded to cm), and works .45 m behind its face. Whoever has finished takes a free one or the far half of the longest. An excavator at work clears the stretches that end within 8 m ahead of it, or in the nearer half of what is left, alone. **By eye:** the 8 m. The next metre goes down in eight layers, each when its share of the earth is out by the profile of the cut. **By eye:** the eight, and a pace of ±12 % from man to man. The faster one has the longer stretch, never under 1.52 m, so the squad takes as long as before | [Mercur, *Attack of Fortified Places*, §16, p. 19](https://www.gutenberg.org/cache/epub/59253/pg59253-images.html#Page_19), “single rank at five-foot intervals” | `Skirmish.DiggingStations`, `Skirmish.ShareOut`, `Battlefield.LayerShare`, `Laws.DigPace` | Trenches dug by squads, order preview, time left | `ConstructionChecks.HandDigging`. 48 lines on both maps: finished on average 14 % later than the preview, which leaves out the way there |
| Lining a trench dug by hand | Whoever has opened a metre lines it in .8 man-hours, 6 s in play: floor boards, walls, posts, then the bags one by one. He goes on digging meanwhile, so the line takes no longer. The bags stop rounds from the moment the metre is open. Towards the enemy they lie closed, a course across the crest and a second along it on about two thirds of the way, no higher than .44 m above the ground. The walls stand 1 in 9 | **By eye.** No manual found that counts boards and bags apart from the digging. The 4 to 5 bags of a metre alone are .21 hours by the row for sandbags | `Laws.LiningSeconds`, `Trenchworks.Laid`, `Line.Weld` | Picture of trenches dug by squads. A machine's crew brings the lining along with it | `ConstructionChecks.HandDigging` wants one unbroken run of banks from end to end. Stills of a 12 m line looked at |
| The way along a line | No line is done before its workers have got along it: people and machine at a fast walk of 2 m/s, `Laws.RunTransition`. For the machine that is a game choice: it moves up stretch by stretch. Once the bucket is working, the countdown includes travel to the last unfinished stretch, even across ground already dug by hand. The ring of an outpost is 23.6 m. Whoever still closes up along the line counts | The walk is in the row on gaits | `Laws.WorkSeconds`, `Skirmish.CrewSeconds`, `Skirmish.AlongCut` | Rules, order preview, time left | `EngineeringChecks.Digging` plays 24 m and an outpost with all four machines, the law to the tick |
| How much ground shows through strewn earth | exp(−h ÷ 0.03 m) for a layer h metres deep on average: lumps about 4.5 cm across that fall at random and may lie on one another. **By eye:** the size of the lumps | Random cover of [Gregory 1982](https://scilit.com/publications/247103858fe0b411b94756879fc342fd), as [WEPP](https://infosys.ars.usda.gov/svn/code/third_party/wepp/trunk/wepp.src/covcal.for) uses it for straw | `EarthMesh.Bare` | Earth round nests, bunkers, pads and trenches, picture only. At a bend the full trench profile fits into the available width | Not yet looked at in the game |
| Earth in a trench | Cross-section of the cut as drawn, 2.376 m³ a metre. An outpost is its ring of trench, 56 m³ | Measured on `Battlefield.Deformation` | `Battlefield.TrenchEarth` | Both rows above | A cut 1.23 m deep |
| Building | The bucket digs while everybody else does the handwork. Then the driver joins them. Hours = (time at the bucket × the hands he is worth + man-hours) ÷ (his hands + theirs). People who finish first take up spades. Hands are the building's own staff, the squads that help and, on a house or nest, its garrison while no enemy is in sight | The two rows above with the man-hours below. No squad speeds up a bucket | `Laws.WorkSeconds`, `Blueprint.Effort` | Rules, `Skirmish.BuildTimes` for the excavator alone and with the selected squad, time left, the computer | `EngineeringChecks.WorkHours` builds every kind of work and compares each tick with the law, a captured excavator included. Machine works take exactly the time shown |
| Sandbags | Man-hours = bags drawn ÷ 20, filled, carried and laid. A nest has 224, a metre of wall 35.1, the windows of a farmhouse 442 | [HESCO](https://cdn.homesteadingforum.org/attach/133/133330-engineered-fortification-systems.pdf#page=18), p. 18: 1,500 bags are ten men's work for seven hours, 21.4 each. [U.S. Army Corps of Engineers trial, 2005](https://ndia.dtic.mil/wp-content/uploads/2005/triservice/track6/sills.pdf#page=15), p. 15: 205.1 man-hours for [85 ft](https://coastalhydraulicslaboratoryfact.tpub.com/EFFLaboratoryTestResults/EFFLaboratoryTestResults0002.htm) of wall at [45 bags a foot](https://juneau.org/wp-content/uploads/2024/10/USACE-Flood-Fight-Handbook.pdf#page=20), 18.6 each | `Laws.BagRate`, `Masonry.Bags` | Building | A nest takes 11.2 man-hours. [FM 101-10-1/2, 1987](https://archive.org/details/FM_101_10_1_2_O_T_L_D_D_P_F_1987), table 1-27, gives a machine gun position 7, with overhead cover 12. [AFPAM 10-219 vol. 5, 2012](https://www.wbdg.org/FFC/AF/AFP/afpam10_219_v5.pdf#page=249) plans 16 and 17 bags an hour, p. 248, and 10 for a wall ten feet high, p. 263 |
| Forward base, medbay, depot, radio station, bunkhouse | The man-hours of every part the model shows. Frame tent 9 for 60.4 m² of floor, hut with rigid walls 90 for 138.2 m², heater 1, lamps .5, generator 1, 10 m mast 2/3 and its radio as below, fuel bladder 12 for 37.9 m³, .25 for each heavy piece the excavator sets, and bags as above | [AFPAM 10-219 vol. 5, 2012](https://www.wbdg.org/FFC/AF/AFP/afpam10_219_v5.pdf#page=153), p. 152: 650 square feet in "nine labor hours". [P. 157](https://www.wbdg.org/FFC/AF/AFP/afpam10_219_v5.pdf#page=158): a crew of six puts up 48 by 31 feet "on a prepared surface in about 15 hours". Table A6.1, [p. 237](https://www.wbdg.org/FFC/AF/AFP/afpam10_219_v5.pdf#page=238), [239](https://www.wbdg.org/FFC/AF/AFP/afpam10_219_v5.pdf#page=240) and [248](https://www.wbdg.org/FFC/AF/AFP/afpam10_219_v5.pdf#page=249): heater, floodlights, 10,000-gallon bladder with its pipes, generator, a wall section set by a loader. Mast: [TekMast, 2025](https://www.targikielce.pl/storage/file/core_files/2025/7/22/c39401ab85829e95c52b6c77113b8d46/PP-2221-E-TC-TekMast-VMS-M-leaflet.pdf), two operators in under 20 minutes | `Blueprint.Catalog`, `Laws.TentHours` and the lines beside it | Building | 42.7, 7.3, 6.8, 8.8 and 31.5 man-hours. The base has 409 bags round it and two walls of 3.5 m on its front, up to its corners with 5 m open between them for a vehicle or a squad in line, at the 35.1 bags a metre of any sandbag wall, `Blueprint.FrontRun`; they add their own price, 2 a metre. The handbook gives the older frame tent the same nine hours, p. 157, and a folding shelter of 300 square feet 30, p. 155. [That tent's manual of 1984](https://archive.org/details/DTIC_ADA149244), p. 1, has four men put up 320 square feet in 20 minutes, a third of our hours |
| Radio on the air | Half a man-hour for every mast that carries a radio: earth rod, power cable, antenna, tuning. A dish link takes 5.6 more. Three people find its bearing in 9.8 minutes, fit the dishes in 7.2 and the feeders in 10.2, cable the cabin in 29.1, start the sets in 20 and line the dishes up in 36 | [STP 11-25C13, 2005](https://armypubs.army.mil/epubs/DR_pubs/DR_a/pdf/web/stp11_25c13.pdf#page=52), task 113-620-1044, p. 3-26: one soldier within 30 minutes. [U.S. Army Research Institute, report 1524, 1989](https://archive.org/details/DTIC_ADA211799), table 7, p. 61, two dishes of 6 ft, mean times | `Laws.MastHours`, `Laws.LinkHours` | Building | In the same trial three people took 156 minutes for a whole terminal, averaged over 30 set-ups, p. 67. That is 7.8 man-hours, our radio station takes 8.8. The terminal's specification plans two people and one hour. Lining up was timed only three times, 8 to 85 minutes |
| Bunker | 5.7 m³ for the bucket and 24 man-hours. On a finished nest the nest's hours are saved | FM 101-10-1/2, table 1-27: a wood or steel frame position with 30 inches of cover takes 32 man-hours with hand tools, 8 of them for that earth at the spade rate | `Blueprint.Catalog` | Building | The same table gives 30 with precast slabs, 38 as a concrete arch, 42 with concrete logs. Six to ten men assemble a modern steel shelter in [eight to ten hours](https://metinvestholding.com/en/media/pdf/pdzemn-fortec-vd-metnvestu-yak-stalev-krivki-gosptal-ta-komandn-punkti-zbergayutj-zhittya-na-front-liga-net) |
| Loading and unloading a supply truck | 1.25 hours for a full load of 360 at either end, 9.4 s. Part of a load takes its share, as do the 120 stores a carrier holds | FM 55-15, 1997, p. 3-12 to 3-13: 2.5 hours for loading and unloading a straight truck, each round trip | `Laws.LoadSeconds` | Rules | It was 5 s. Stores change hands every half second, so a full load takes 9.5 s. A base's own truck carries 120 and takes 3.1. `SupplyChecks.TruckLoad` times it |
| Roadblock | 8 man-hours, shared by the squad | [FM 20-32, 2004](https://archive.org/details/fm-20-32-mine-countermine-operations-2004), table 2-3, p. 2-20: a concertina roadblock takes one squad an hour. Table 2-2 counts a squad as seven soldiers and an NCO | `Laws.RoadblockHours`, `Skirmish.FieldSeconds` | Rules, progress bar | Three engineers 13.3 s, six riflemen 10. It was 4 and 8. Ours is a row of linked trestles, so wire is a stand-in. The manual's squads are engineers. Counting them as trained hands would make it 20 s and 15 |
| Camouflage net | **Game choice** of 7.2 man-hours for the full position | [FM 20-3](https://archive.org/details/CamouflageConcealmentDecoysFM203), sample battle drill for an infantry fighting vehicle: three crew members, set up "within 20 minutes" | `Laws.NetHours`, `Skirmish.FieldSeconds` | Rules, progress bar | Three engineers 12 s, six riflemen 9. The drill alone would give 1 man-hour. `EquipmentChecks.WorkHours` times both, for a full squad and one that lost a soldier. The drawn net's sag (45 cm), drawn-in edges and leaf sizes in `EquipmentView.cs` are **by eye** |
| Work in the field that is interrupted | The rule of the building sites: every tick adds the share that the hands there at that moment get done, and the share stays with the place. A soldier who is pinned, under fire, being treated, treating somebody or hasn't heard the order doesn't count. Any squad can go on, at its own speed and without paying again. Given up with **Clear field** or **Clear passage**, the place returns the supplies for what isn't built | No law of its own. The hours come from the rows below, with **game choices** where there is no source | `Workplace.Advance`, `Skirmish.HandsReady` | Building sites, roadblocks, nets, observation posts, minefields, temporary bridges, clearing wire, walls, traps, roadblocks and rubble | `EquipmentChecks.HalfDone` stops engineers halfway through eight kinds of work and lets riflemen finish it. `TemporaryChecks.Handover` lets engineers finish an excavator's bridge. A bridge goes on only from the bank where it was begun |
| A field that is half cleared | It stays dangerous until the last mine is out, and the label shows how far it is | FM 101-10-1/2, 1987, table 1-17: the hours are for a lane of full width, by its depth. Halfway through, mines still lie across the whole width ahead | `Minefield.Threatens` | Rules, field label | The field is as wide as the lane, so there is no safe part to cross by |
| Laying an AP or AT field | 8 man-hours, shared like a roadblock | FM 20-32, 2004, table 2-3, p. 2-20: a point minefield takes one squad an hour | `Laws.MineLayHours`, `Minefields.Seconds` | Rules, field label | Three engineers 13.3 s, six riflemen 10. It was 4 for both. The squad-hour counts the soldiers who cover the one at the mines. It starts when he is inside the ring, and the field goes live once he is out of it |
| Clearing an AP or AT field, or a decoy | The field is 8 m across: a lane 8 m wide through 8 m of it. Engineers 30 + 233.5 man-hours for every 100 m, 21 here. Others 152 + 233.5, 31 here | FM 101-10-1/2, 1987, table 1-17, p. 1-15: finding the mines with a detector 27 to 33, getting them out 220 to 247, both for an 8 m lane. Probing a 1 m footpath 16 to 22 | `Laws.MineClearHours`, `Minefields.Seconds` | Rules, field label | Engineers 35.1 s, riflemen 38.6. It was 3 and 10. That a squad without a detector probes eight footpaths side by side is our own step. `EquipmentChecks.MineHours` times both jobs, for a full squad and one that lost a soldier |
| Temporary bridge | **Game choice:** 14.4 man-hours, and an excavator does the work of six people. That is 24 s for three engineers, 18 for an excavator. Fewer engineers need longer | [FM 5-34, 2003](https://archive.org/details/FM_5_34_E_F_D_2003), table 10-27: nine people put up the shortest prefabricated bridge in the table in half an hour by day. That would be 7.5 s for three engineers and 34 for an excavator's driver | `TemporaryBridges.Seconds`, `Laws.WorkSeconds` | Rules | Which kind of bridge ours is isn't settled, so that figure may not be its own. The times stay until it is |
| What a hit takes from a house | (0.4x + 0.6x⁴) ÷ (3.5 × (floor ÷ 60 m²)^⅔), with x = the round's breach ÷ a howitzer's. Floor on all storeys. Light rounds count in proportion, heavy ones with the fourth power. Sandbags take off up to 30 %, a fire goes on by its own law | A game choice, no engineering: a small house stands three or four direct hits of heavy artillery, a medium one six to eight, a mortar needs two to three times as many. The power of ⅔ follows the outside of the house | `Laws.HouseLoss` in `Skirmish.Damage` | Every house. Bridges, walls and field works keep their own numbers | `BuildingChecks.Yardstick`, `StructuralDamage` |
| When people leave a shelled house | A shell into a house with less than half its strength left. They go back in 8 s after the last one, and stay throughout if told to hold | Our own rule, **by eye** | `Structure.DriveOut`, `Section.Regroup` | Both sides | `BuildingChecks.ShelledOut` |
| Clearing a house's rubble | Its cubic metres (`Laws.RubbleVolume`, see "A falling house") at the pace of digging: `Laws.WorkSeconds`. Three engineers take 200 s for a cottage of 85 m³, six riflemen 150, an excavator 5 to 7. | As for digging | `FieldEngineering.ClearSeconds` | Rules | Soil's rate on a loose heap counts the loosening twice, but broken rock takes fewer trips and fills the bucket less (130 an hour, .70 to .90). Together 7 % slower than here, so the digging rate stands |
| Clearing wire, walls, tank traps and roadblocks | **Game choice:** 2.4 man-hours for a gap in wire, 4.8 for a wall, trap or roadblock. Without the engineers' tools it is 8/3 as much work, for U.S. crews four fifths. An excavator does the work of three engineers. That is 4 and 8 s for three engineers and twice that for six riflemen | None found that gives a time for this work | `FieldEngineering.ClearSeconds`, `Laws.WorkSeconds` | Rules | The amounts are set so that a full squad keeps the times it had. Without the 8/3 six riflemen would open wire in 3 s, faster than engineers |
| Observation post | **Game choice:** 4.8 man-hours, 8/3 as much without the engineers' tools. That is 8 s for three engineers, 16 for six riflemen | None | `Skirmish.FieldSeconds` | Rules, progress bar | |
| How long a town house is | As long as surveyed ones: 14.4 m for the cottage and the bakery, 15 for the draper's and the inn, 14 for the post office. Depth and storeys stay. The added length holds whole window bays 2.05 to 2.25 m apart at the front and 3.1 at the back, so doors and windows keep their size and every window is a place for one man | [Log house for two families](https://world-housing.net/wp-content/uploads/2024/09/record_56.pdf#page=3), 14.4 m. [Two-storey house, Romania](https://world-housing.net/wp-content/uploads/2024/09/record_84.pdf#page=3), 10 to 15 m. [House, Slovenia](https://world-housing.net/wp-content/uploads/2024/09/record_88.pdf#page=3), 10 to 14 m. None of them is a shop, a bakery or a post office: those take the size of a house of their storeys | `street_building` in `Art/streets.py` | Rules, models, inside, map | The rules read the same sizes from `Architecture.json`, and the rooms follow in `Structure.Rooms`. Places at windows went from 8 to 14, 16 to 28 and 20 to 32. More than 32 do not fit into the bits a house keeps. Apartment blocks, barns and works are still smaller than real ones |
| How good a window is as a lookout | What a man there sees of sixty places round the house or outpost: twenty directions, 6, 20 and 80 m from the wall. Told by the order which way to watch, each man counts the places within 45° of it again, for 16 each, in place of the guess that the enemy's side is the one. **By eye:** the three distances, near the wall, across the street and far down it, and the 45° and 16 | None | `Structure.Views` in `Posts.cs` | Who takes which window, and which place in the ring of an outpost | Measured from the wall and turned with the house, so both halves of a mirrored town choose alike |
| How long a struck window is avoided | 9 s, the time a threat is remembered anyway (`Person.ThreatMemory`). It starts as the worst place in the house and gets better evenly until then. **By eye:** that it fades evenly | None | `Structure.Strike` and `Worth` in `Posts.cs` | Whoever was struck there, and everybody else who looks for a place | 32 staged fights: 47 moves away from 184 struck windows before, 119 from 178 after, against a truck with a gun |
| Laying an IED, an alarm or a decoy | **Game choice:** 2.4 man-hours for engineers, 3.2 for riflemen, 4 s for either squad | None | `Minefields.Seconds` | Rules, field label | |
| Clearing an IED or an alarm | **Game choice:** 1.8 man-hours for engineers, 8 for riflemen. That is 3 s for three engineers, 10 for six riflemen | None | `Minefields.Seconds` | Rules, field label | |
| Handing stores from a truck to a squad or vehicle | **Game choice:** 15 stores every half second, 6 from an armoured carrier | None | `Skirmish.TruckRate` | Rules | |
| Deliveries to headquarters | The first truck sets off immediately and unloads after the approach and transfer (normally 11 + 3 s). After load n, the next gap is the shorter of n clear round trips and the normal interval. A clear trip is both legs and unloading rounded up to the next whole second (normally 26 s). A standard fleet then delivers every 45 s, six hours of real time: 32 km each way and 2.5 hours for loading and unloading, which leaves it 18 km/h on the road. The rear edge nearest the yard supplies both the truck and the reinforcement gates. A visible leg includes the approach beyond the mist. The 11 s slot covers 106–202 m on Red Salt and Foundry. The two quarter-time ramps make the effective cruise time ¾ of the leg. Outside that range, use the nearer end speed and round time up to a tick. The city bake checks the whole spur with the truck hull. **Game choice:** more trucks share one lane. The second cuts the wait to 36 s, the third to 31, each further one by a second and brings 10 supplies more a load | FM 55-15, 1997, p. 3-12 to 3-13, and [FM 101-10-1/2, 1987](https://archive.org/details/FM_101_10_1_2_O_T_L_D_D_P_F_1987), p. 3-2: local haul of 32 km one way at 16 km/h on poor roads and 32 on good ones, 2.5 hours of loading and unloading a round trip. That is 34 to 49 s here | `DeliverySchedule.GapAfter`, `IntervalFor`, `WaitingStores` | Rules, headquarters panel, the computer | By the handbook every truck makes its own trips. Two would bring 320 supplies a minute, eight 1,280. The game gives 200 and 392, so eight trucks by the book would triple late supplies. The shared lane stays because supplies set the pace of a battle |
| People to recruit | **Game choice.** Each army starts with a full headquarters reserve and the stores that accompany those recruits at the usual delivery ratio (12 × 120 / 3 = 480). Explicit supplies stay as chosen. Below a full stock, the base infantry price buys a reserve of one squad and less gives none. The first truck brings up to one squad of recruits if beds are free. Later trucks bring up to a quarter of the army’s beds, rounded down and limited by free beds at loading. Headquarters has twelve beds. Each bunkhouse adds eight, enough for two more recruits per delivery. | The number of beds per hut is a design choice. | `MatchRules.DefaultSupplies`, `MatchRules.OpeningRecruits`, `DeliverySchedule.NextLoad`, `Force.Beds`, `Force.DraftFor`, `Blueprint.Beds` | Recruitment, headquarters and the commander | `Force.SecondsFor` uses the longer wait for supplies or people. A loaded truck keeps its cargo. |
| How long until a job starts | The way there at the unit's own pace, to a place with a tenth of its reach to spare (**by eye**), then until the trucks have brought the supplies and people it lacks, then the work | Movement and [deliveries](#enemy-force-size) above | `Skirmish.WaySeconds`, `Force.PaidIn` | Build marker, cards | `EngineeringChecks.GoesThereFirst` sends squads and crews from afar to nine kinds of job and lets one wait for supplies |
| Wire | .1 man-hours a metre | FM 101-10-1/2, table 1-22: 30 man-hours for 300 m of triple concertina | `Blueprint.Catalog` | Building | Six riflemen do the work on 10 m in 1.3 s and take 5 s to get along it |
| Earth barrier | 1.293 m³ a metre for the bucket, 1/15 of a man-hour to unfold the cells | HESCO, p. 18: two men and a machine need less than 20 minutes for 10 m | `Blueprint.Catalog` | Building | The volume of the cells as drawn |
| Trained hands | An engineer does one and a half men's handwork. That this holds for all of it, spades included, is our own step | FM 101-10-1/2, table 1-22, note 3: "Multiply these figures by 0.67 when experienced troops are being used". [FM 5-34, 1987](https://archive.org/details/FM_5_34_E_F_D_1987), table 3-12, p. 3-26: 32 man-hours against 48 for 100 m of minefield | `Laws.Hands` | Building, digging | Two trades, the same third |
| Time to build before the enemy comes | The excavator's [drive](#driving) there, then the time to build without any help. The computer sends it only if every armed enemy on report is by then more likely than not too far away to make out the site, 67.8 m by the next row | The building time above and [Last reported position](#last-reported-position) | `Commander.StandsIn`, `Commander.AloneFor` | The computer: forward bases, posts, services, refits, clinics, and how early a bunkhouse has to be started | `DecisionChecks.ForwardBaseCrew`: a squad reported 5 m inside that distance sends the base further back, 5 m outside it does not |
| Who is at a place | Whoever stands there makes out even a man lying still in the open, in clear daylight | [Law of sight](#sight), asked for that man. That such a man counts as being there is our own rule | `Skirmish.ContestRadius` (`Laws.Eye.Still`), seen now `Skirmish.At`, on report `Sighting.ChanceAt` | Contested supply and repair, and the computer: defenders at a target, whom to take on along the way, houses beside the road, flags, its own yard, abandoned buildings | 67.8 m. It was 70 m for supply and eight distances from 30 to 65 m for the computer |
| The last stop before they go in | From there a rifle hits a man on his feet more often than it misses him, a settled shot at somebody in the open | [Where a direct round lands](#where-a-direct-round-lands) | `Laws.RangeFor`, `Commander.CloseReach` | The computer: where a flank ends | 25.0 m, used to be 24 |
| Where a launcher team waits for a vehicle | As far as its weapon still hits, but no further than somebody at the target makes out a man lying still | Two laws: the weapon's effective range and [sight](#sight) | `Commander.TownFlank` with `LauncherSpec.Effective`, `Laws.Eye.Still` | The computer in Town Control | 67.8 m, used to be 62 |
| The side squads were bled from | Losses on the way into a town count against that side of it, 20° to either side of it too, as much as a failed attack on a side does: 25 × 1.3 points of the way’s score, fading over ten minutes | The staff’s record of failed attacks | `Commander.NoteBloodied`, `Bled` in `TownFlank` | The computer in Town Control | 18 battles against a squad that held still, a new attacker every 100 s: the same 45° side as the time before went from 42 of 103 to 25 of 97 |
| When their ambush opens | A guard with nobody about holds its fire until one it has in view is as near as a rifle hits a man more often than it misses him, until rounds come in at it, until a friend it can see within rifle range shoots or is shot at, or until the men it watches draw 10 m off again inside that range. A new order ends the wait. A drone overhead is still shot at | [Where a direct round lands](#where-a-direct-round-lands) | `Skirmish.KeepAmbush`, `Commander.CloseReach` | The computer in Town Control, not in the guided battle | 10 squads walking at one held house: first shot at 116 m before, 83 to 105 m now. Losses as before |
| When your held squad says “in our sights” | A squad on hold fire has an enemy on foot in view as near as their ambush opens: once, until nobody has been that near for ten seconds. Allow fire and its tag beat while it lasts. It never fires by itself. Not launcher teams | The same law | `Skirmish.CueAmbush`, `Section.InSights` | Your squads | 23 battles in which they walked into the sights: released on the call they lost 2.7 men and yours 0.35, released 5 s late 2.1 and 0.8 |
| Where a launcher team takes on a parked vehicle | At a window that looks on it, with a door it hasn't in view. In the open only where the weapon wins more often than not: a carrier's flank, a missile from far out, a rocket from close in. Against a tank nowhere in the open. The order names the vehicle, and the man with the missile takes the window that looks on the place it was reported at | Counted in our own duels, set by eye from there | `Picture.Takes` with `Favoured`, `Overlooks`; the window `Person.WatchReport` with `OrderDetails.Quarry` | Town marches and attacks alike (`Hunt`) | `TownChecks.HuntingGround` over six starts, `DecisionChecks` for an attack, `BuildingChecks.HuntingWindow` for the window |
| Which town a gun vehicle stands against | Any whose middle or quarters it has in its sights and within reach, however far off it is parked. It counts there as much as one in the streets, launcher teams are sent after it from there, and nobody sends a vehicle with only a machine gun into its view | The line of sight itself, over the public map | `Picture.Covers`, `Against`, `Outgunned` | The computer in Town Control: odds, hunts, support | 48 paired battles on Foundry against a side that only stands and shoots, before and after: own losses 15.9 → 10.1 (−5.8 ± 1.5), won 27 ± 12 s sooner. Losses on Red Salt and Fallujah as before |
| Whether somebody gets there unseen | The straight way there is asked every 20 m, a sixth of rifle range: once out of a heavy weapon's sight it never comes back into it. A hurt squad on its way home is only asked about the place where it passes closest, for it has to go | The line of sight itself, over the public map. The step is the one the staff's old survey used, set by eye | `Commander.Unseen` with `Picture.Crosses` | The computer: scouts, cover nearby, trucks and who meets them, repair, abandoned vehicles | 72 paired battles on Foundry against the base: own losses 14.9 → 10.2, a town without a squad at the end in 19 % → 1 %. Asked about the closest place alone, scouts on Fallujah went into a house in front of the enemy yard |
| Which parked vehicle a raid team is sent after | The one likeliest still within reach of its launchers when it gets there, on foot or by a truck or helicopter that is free, and at least as likely as not. The same chance says which targets are worth buying a team or a transport helicopter for | [Last reported position](#last-reported-position) | `Commander.There` with `Laws.ReportChance`, `Journey`, `Commander.RideToRaid` | The computer in Town Control | 21 battles of 30 minutes, before and after: 27 of 46 → 31 of 44 teams on a hunt, 14 → 16 fired. A target counts for a purchase once it has been reported twice in one place and is likely still there after building and walking up. `DecisionChecks.CarrierWork` |
| Visual contact | Resolvable cycles, contrast and extinction | [Recognition and search](#sight) | [`Laws.Optic`](../Assets/Scripts/Simulation/Laws.Sight.cs) | Look, tracking, camera, terrain survey | Standing peer 130.9 m, unreported truck at 140 m stays hidden |
| Opening view in every mode | Bottom to top on the level ground through the pivot is one [yard reach](../Assets/Scripts/Simulation/ControlHistory.cs). With pitch P and vertical field of view A the centre span is reach × sin P × (1 − (tan(A/2) / tan P)²). | Ray intersections, framing chosen for play | [`FieldCamera.SetOpening`, `FieldCamera.FrameRoute`](../Assets/Scripts/View/FieldCamera.cs), [`FieldGame.BuildBattle`, `FieldGame.FrameSelection`](../Assets/Scripts/FieldGame.cs) | Start at headquarters unless the first squad is beyond one yard reach. With no selection, Locate frames the opening route with three quarters of a town search radius at each end, or both headquarters with one yard reach around each. | `CameraChecks.Run` checks the opening ground span and its restoration after the title camp. |
| Following a crew member | At the inward stop, each new wheel gesture frames the next occupied post or bench from its side. Aim at the animated chest, raise the lens by chest-to-crown height and leave half the hull width plus one standing torso height divided by the tangent of half the vertical field of view. | Camera geometry | `FieldCamera.Follow`, `FieldView.SeatPoint` | Outside the hull. Vacant seats fall back to the vehicle. | Hull clearance |
| Following a helicopter | The lens starts 20° below level, at the same distance from the middle of the hull. A drag tilts it from 10° up to 50° down and turns it, and the tilt stays when the player takes the gun or gives it back | Set by eye: the landing place stays in the picture on the way down | `FieldCamera.Follow`, `FieldCamera.Lay` | Picture only. A seat is looked into level | RedSalt, the last 20 s of a lift: the landing place is in the picture 91 % of the time, 85 % level |
| Looking through a scout drone | The lens is at the drone and looks at the middle of its patrol (at itself while it hovers or flies over). The wheel takes the patrol camera from 24 to 162 mm on a 24 mm gate, so the picture is 53° high at the wide end and 8.5° at the long end. Only what the side sees is drawn | The patrol camera's two focal lengths (below) | `FieldGame.DroneShot`, `FieldCamera.LensShot` | Picture only. Patrol only. By day and night the picture is in colour: these cameras have no thermal | 40 m up on a 42 m orbit looks 44° down from 58 m: at that distance the picture is 58 m high wide, 9 m long |
| Ground vehicle camera impulse | Apply the chassis rotation relative to its loaded rest on the same grade once, in world space. FleetView already integrates launch impulse and plate momentum through the suspension. | Suspension model | `Laws.MountImpulse`, `Laws.Momentum`, `Laws.RecoilVelocity`, `VehicleSuspension.SuspensionTurn` | Only a live ground suspension replaces burst shake. On foot and in helicopters, Follow uses the local view span even from a wide map. | Loaded rest pose |
| Looking through a sight with the soldier's own eye | Light leaves the eyepiece through a disc as wide as the front lens over the power, 7.7 cm behind it. The picture fades as the eye's own 3 mm pupil slides off that disc and is black once it has left it. A collimator has no such disc. Its mark, and a telescope's, lies at an angle to the bore and not at a place on the glass, so it stays on the target when the eye moves | 1P78 6 mm: [data sheet](https://gunrf.ru:443/rg_pricel_1P78_eng.html). PSO-1 24 mm at 4x. [EOTech](https://www.eotechinc.com/model-exps3-1tm-hws): ring of 68 minutes, point of 1 | `Art/sights.py`, `SightGlass.shader`, `SightGlass.cs` | The view through a soldier's eyes | Pictures of 25 soldiers from the eye on the axis; the three medics carry the rifleman's rifle |
| Field sound | Integrate the A-weighted spectrum and the bass band separately. Radio and interface sounds bypass field gain | [Salomons 2024, equations 1–7 and tables I–II](https://doi.org/10.1121/10.0030301), [ISO 9613-1 atmospheric loss](https://acoustic-toolbox.readthedocs.io/en/latest/standards/iso_9613_1_1993/) | [`Laws.Loudness`](../Assets/Scripts/Simulation/Laws.Sound.cs) | `FieldAudio` and `BattleBus` | 24 events at 22, 99 and 300 m, twelve plays each and two match replays |
| Trees in a wide view | One spray in three, each grown by ∛3 so that together they fill the same volume. Chosen to match leaf colour, place and direction as seen through the leaves around them, `exp(−.55 n)` for `n` sprays in the way (Beer and Lambert) | Rendered against the nearer mesh on the same ground | `Art/autumn.py`, `thin` | Picture | Sunlit side 2 % and shaded side 4 % brighter on average over 17 trees, 12 views each. The flat pictures before it: 20 and 6 %, single species up to 31 % |
| Starting and stopping on foot | Exponential start, constant braking | [Rush and stop measurements](#starting-and-stopping-on-foot) | [`Laws.FootVelocity`](../Assets/Scripts/Simulation/Laws.Stride.cs), `Laws.MovingTime` | Foot movement, walking and stopping behind one another in a house, giving way to traffic | 5 m and 30 m rushes, braking distance, first step at a handover |
| When the next man climbs in | As soon as the last hand of the one before has left the edge: 1.02 of the 1.5 s over a tailgate, .50 of .9 s up a step or through a low door. A tailgate as wide as the bed has two halves, one for each bench. Any other door takes one man at a time | The recorded movements themselves, `boarding` and `stepping` in [work.py](../Art/motion/work.py). No published time for a hurried squad was found | `Profile.SillTicks`, `Section.OnLeft` | Everybody who gets in. Getting out keeps `Section.StepTicks` | Six men from eight sides into every vehicle but the bus: 3.6 to 5.0 s from the first on the edge to the last one seated, .04 to .15 s longer than before. Nobody shares an edge |
| Sun and sky | Sun path, clear-day light, colour by air mass, adaptation | [Atmosphere and lens](#sun-and-sky) | [`Laws.Daylight`](../Assets/Scripts/Simulation/Laws.Sun.cs) | Picture | 59° and 32° at noon, 102 and 55 klx, 3.4 lx at the end of dusk |
| M127 illumination | Cosine law | See below | `Laws.LightPool` | Simulation, preview, picture | 25 s, 88.3 m at opening height |
| How bright a vehicle's lamp and its glow look | Cube root of the lamp's light over the ground's, veil in the eye 10 × lux ÷ angle² | [Lamps on vehicles](#lamps-on-vehicles) | `Laws.BesideGround`, `Laws.EyeVeil` | Picture only: brake, loading, ambulance and digger lamps | Table in the section |
| Light from flames, bursts and guns | Candela from projected area, lux from distance and facing | [Firelight](#firelight) | `Laws.FlameCandela`, `Laws.CoreCandela`, `FieldEffects.BurstCandela`, `FieldEffects.BurstLight` | Picture only | A 1 m radius gives 2036 cd at full strength |
| What stands in the light of a fire or a flash, and what house fronts give back of it | Straight rays, half-shadow 2R(1/a − 1/r) behind something a metres away; fronts spread what they get by the cosine law | [Shadows from fires](#shadows-from-fires) | `FireShade` in FireShade.cs and `ReflectedSky.hlsl` | Picture only. The rules ask `ClearSight` whether such light reaches a man | Foundry (445, 685), a wreck with 21 houses round it: all behind them dark, up to 0.45 lx given back at 20 m where 1.1 lx fall |
| How the lens takes to fires | The lens adapts to the flame by its share of the ground light. Perceived brightness follows the cube root of the luminance ratio | Stevens' power law, as for lamps; flame from [SAND2005-7144](https://www.osti.gov/servlets/purl/876525-1nTWWK/#page=15); [Firelight](#firelight) | [`Laws.FireLens`](../Assets/Scripts/Simulation/Laws.Burning.cs), `Lamps.Firelit` | Picture only | Sand under 20 lx is drawn 7.3 times darker than the flame, in nature 391 times. One wreck at night at 22 m takes 2.4 stops off everything but the flames |
| The ball of fire when a vehicle's fuel goes up | D = 6.48 × m^0.325 metres across, t = 0.852 × m^0.26 seconds, for m kilograms in the ball | [TNO Yellow Book, CPR 14E](https://content.publicatiereeksgevaarlijkestoffen.nl/documents/PGS2/PGS2-1997-v0.1-physical-effects.pdf#page=642), eq. 6.90 (the radius, 3.24 × m^0.325) and 6.91, p. 6.91 | `Laws.Fireball` | Picture. Free for the sound. The fuel leaves in four gushes, and each takes the law's size and time for its own share (`Gush`) | m, D, t, and what had been set by eye before: .33 kg 4.5 m .64 s (4.5, .6). .6 kg 5.5 m .75 s (5.5, .8). 1.27 kg 7.0 m .91 s (7, 1.0). 8.5 kg 13.0 m 1.49 s (13, 1.6) |
| Wind near the ground | Logarithmic wind profile over short grass or bare ground relative to the wind at the reference height | [WMO Guide 8, chapter 5](https://old.wmo.int/extranet/pages/prog/www/IMOP/publications/CIMO-Guide/Prelim_2018_ed/8_I_5_en_MR_tc.pdf#page=13), the logarithmic wind of eq. 5.3 | [`Laws.WindShare`](../Assets/Scripts/Simulation/Laws.Burning.cs) | `WindAt` in `FieldEffects.cs`: dust, smoke and vapour, picture only | At 1.3 m .65 of the wind at ten, which is what every cloud drifted with before |
| How far the smoke of a fire bends over | Briggs plume rise solved for downwind distance. The fitted coefficient uses the convective share of heat, estimated at 70% | Briggs, in [EPA ISC3 vol. II](https://gaftp.epa.gov/Air/aqmg/SCRAM/models/other/isc3/isc3v2.pdf#page=25), eq. 1-22, p. 1-11, solved for the way | [`Laws.SmokeDrift`](../Assets/Scripts/Simulation/Laws.Burning.cs) | `Blaze` in `FieldEffects.Bursts.cs`, picture only | In the 1.3 m/s breeze a 10 MW wreck's smoke has gone 3.0 m at 10 m of height and 8.5 m at 20 m. The flames follow the same law. The two published laws for a leaning flame disagree here, 0 to 16° against 40 to 45° |
| How hard a room burns through its window | Ventilation-limited power in MW follows opening area times the square root of its height. The wood example assumes a combustion factor of 0.8 and 17.5 MJ/kg | [EN 1991-1-2:2002](https://www.phd.eng.br/wp-content/uploads/2015/12/en.1991.1.2.2002.pdf#page=54), eq. E.6, p. 52 | [`Laws.VentedFire`](../Assets/Scripts/Simulation/Laws.Burning.cs) | [How hard a house burns](#a-burning-house), and how far its smoke bends over | 1.7 MW for a window 0.94 m wide and 1.2 m high |
| How high the flames of a burning vehicle stand | Flame height rises with heat output and falls with bed diameter. Every place that burns on a hull takes the same share of its fire and of its bed area | [NIST IR 8521](https://nvlpubs.nist.gov/nistpubs/ir/2024/NIST.IR.8521.pdf#page=8), eq. 3 and 4, p. 2 (Heskestad). Checked on [NIST TN 2083](https://nvlpubs.nist.gov/nistpubs/TechnicalNotes/NIST.TN.2083.pdf#page=18): 1.10 ± 0.22 m measured over 256 kW on 1 m, 1.14 by the law | [`Laws.FlameHeight`](../Assets/Scripts/Simulation/Laws.Burning.cs) | Picture | With two openings, before and then: pickup 1.1 m → 3.1 and 2.6. Carrier 1.3 → 5.0 and 4.1. Tank 1.3 → 4.3 and 3.6, with its rounds 3.1 → 5.8 and 4.7. Truck 1.7 → 6.1 and 5.0. Helicopter 1.1 → 4.8 and 4.0 |
| Dust from wheels and tracks | Dust per metre depends on vehicle mass and the silt fraction on bare ground or silt loading on pavement. It scales with speed relative to the midpoint of the measured range. It rises in step with the height of the vehicle. Half of it comes loose under the first wheel and rolls out along the hull half as high as the vehicle, the other half is lifted behind the last wheel: both halves by eye, after a [photograph of an M1](https://commons.wikimedia.org/wiki/File:Abrams_kicks_up_dust_140821-A-SF231-268.jpg) | EPA AP-42 [13.2.2 eq. 1a](https://www.epa.gov/sites/default/files/2020-10/documents/13.2.2_unpaved_roads.pdf#page=4) and [13.2.1 eq. 1](https://www.epa.gov/sites/default/files/2020-10/documents/13.2.1_paved_roads.pdf#page=4), [WRAP table 6-6](https://default.sfplanning.org/temp/Air%20Quality%20For%20EP%20and%20Consultants/Air%20Quality%20References/WRAP%202006.pdf#page=102) for speed, [EPA haul road report, p. 8](https://www.epa.gov/sites/default/files/2020-10/documents/haul_road_workgroup-final_report_package-20120302.pdf#page=8) for height | [`Soil.DustTorn`](../Assets/Scripts/Simulation/Laws.Soil.cs) | `RoadDust` in `FleetEffects.cs`; a hull out of sight still shows its trail, and the desk calls its direction (`SightDust`) where one stands 5 m clear in daylight and takes half the light: 18 m² of cover a gram, both by eye | At 10.7 m/s on a desert road 1.0 g/m for a 2.5 t pickup, 2.1 for a 12 t truck, 3.2 for a 30 t carrier and 4.4 for a 62 t tank. On a street the tank raises 1.9 and the truck 0.36, on a bridge the tank 0.15 |
| Colour of dust | Finer grains of the same ground: absorption over scattering is (1 − R)² ÷ 2R for a colour R, and it falls in step with the grain. Grains in the air are half as wide, by eye | [Kubelka and Munk 1931](https://en.wikipedia.org/wiki/Kubelka%E2%80%93Munk_theory) | `Laws.Finer` in `Laws.Soil.cs`, and `Laws.Stirred` for two powders in one | `Loam` and `Sand` in `FieldEffects.Bursts.cs`, picture only: wheels, tracks, gun blasts, rotors and hits. `Buff` there: a wall of Fallujah, its brick and as much plaster, **by eye**, .62, .59, .51 | Sand of .52, .38, .24 gives .63, .50, .36. In the photograph of the M1 blue is .67 of red on the ground, .65 to .68 in the dust beside the tracks and .78 where it thins out behind. Loam of .225, .19, .14 gives .33, .29, .23, within .013 of what had been set by eye |
| Breath, exhaust and thrown snow in a frost | Warm damp air mixing into cold air, fog shared out among its grains, puffs widened by the eddies of the wind, and drifting snow | [Breath, exhaust and snow in a frost](#breath-exhaust-and-snow-in-a-frost) | `Laws.Mist`, `Laws.Widens`, `Laws.SnowLift`, `Laws.SnowThrown` in [Laws.Cold.cs](../Assets/Scripts/Simulation/Laws.Cold.cs) | Picture only | At -15 °C breath shows until it has come to 273 times its volume, idling diesel from 5 to 103, a turbine never. At 30 °C nothing shows |
| How far around a burning vehicle the ground turns black | Radiation from one point, r = √(F × P ÷ (4π × q)). Dry stalks catch from a flame beside them at q = 12.5 kW/m². A fifth of the heat of a sooty fire, F = 0.2, goes out as radiation | Point source: [TNO Yellow Book, CPR 14E](https://content.publicatiereeksgevaarlijkestoffen.nl/documents/PGS2/PGS2-1997-v0.1-physical-effects.pdf#page=580), eq. 6.5, p. 6.29. Share radiated: [HSE RR1196](https://www.hse.gov.uk/researcH/assets/docs/rr1196.pdf), p. 32 and 33, .1 to .21 for crude oil, .2 for all fuels in WHAZAN. Limit: [Liang et al. 2022](https://ira.lib.polyu.edu.hk/bitstream/10397/108048/1/Liang_Smoldering_Ignition_Emission.pdf#page=2), p. 2, for wood | `Laws.Kindles` | Picture | 2.5 m from the middle of a car, 4.4 m of a carrier, 5.0 m of a tank or lorry. Less the hull that leaves .7 to 2.4 m of black beside it. One point is a rough stand-in this close to a fire |
| What burnt grass looks like | Reflectance in visible light: black ash 0.04, alike in all colours; white ash 0.465, 0.445 and 0.43 in red, green and blue; stalks that only charred 0.112, 0.083 and 0.055. **By eye:** how they are shared out, tuft by tuft over 11 to 27 cm | Samples from burnt plots in Kruger National Park, [SAFARI 2000, Landmann and Roy 2004](https://data.ornldaac.earthdata.nasa.gov/public/safari2k/field_campaign/knp_fire_residue/comp/knp_fire_residue_readme.pdf#page=5), read off the figure at 650, 550 and 450 nm | `Crater.shader` | Picture | Until 26 December the black was 0.013 and ended in one cut line. Soot on sand and stone stays as it was, by eye |
| How light the boards of a trench are | Pine left outdoors for nine months reflects 29 % of the light (L* 61; fresh 79, which is 55 %). Six boards from 26 to 32 % average to that. **By eye:** how far they differ, and their colour, a* 6 and b* 25. The pine that was measured had turned more orange (17 and 39); dust and wear take that off. No light is painted in: what reaches the floor of a cut is the business of sun, sky and shadow alone | Scots pine in [Ulay 2023](https://bioresources.cnr.ncsu.edu/?p=43618), results; Y = ((L* + 16) ÷ 116)³ | `Trenchworks.wood`, `Trenchworks.Tone` | Walls, duckboards, steps, ladders and posts of trenches | The mean of the six |
| How long torn plate glows after a fire | A plate d metres thick that loses heat by its glow alone, from both faces: 1 ÷ T³ = 1 ÷ T₀³ + 6 × ε × σ × t ÷ (ρ × c × d). Steel has ρ = 7850 kg/m³, ε = 0.7 and, from 900 °C up, c = 650 J/kgK. It shines with 0.7 of a black body's luminance: 456 cd/m² at 1300 K, 98 at 1200, 16 at 1100 and 1.9 at 1000 (`2^(35.03 − 34.09 ÷ T)`, T in 1000 K). On a screen that is red with 0.225 (T − 0.87) of green and no blue: the eye doesn't take so small a light for white, as it does the light of a fire. It is drawn as ground is that gives back as much light, by the lens for fires and Stevens' cube root (`Shining`), with the red as the measure because the red fills the picture first. Measured by its whole luminance the hottest plate came out salmon pink. By day only a dull tinge is left on dark steel | Stefan and Boltzmann's law, integrated over time. Steel: [EN 1993-1-2:2005](https://www.phd.eng.br/wp-content/uploads/2015/12/en.1993.1.2.2005.pdf#page=27), eq. 3.2d for c, [2.2 and 3.2.2](https://www.phd.eng.br/wp-content/uploads/2015/12/en.1993.1.2.2005.pdf#page=22) for ε and ρ | `Laws.Radiated`, `Shining` in `ReflectedSky.hlsl`, used by `Crater.shader` | Picture | From 1300 K down to 1000 K, where the last red goes at night, in 23 s for 2 mm, 47 s for 4 and 70 s for 6. The corners are .4 as thick as the middle (by eye), so they are dark 2.5 times as soon. The wind would cool it a little sooner, which is left out |
| Throwing by hand | v² = g × (h + √(h² + d²)) for the slowest throw over d metres to a place h metres higher, at tan a = (h + √(h² + d²)) ÷ d. At most 17.5 m/s standing and 15.1 on a knee or lying. If the slowest one doesn't get in, flatter and steeper ones up to that speed. Load has no term: no study we found measured one | Free fall. Speed: [van den Tillaar & Ettema 2004](https://www.jssm.org/volume03/iss4/cap/jssm-03-211.pdf), 21.5 m/s for a 0.41 kg ball, less the 3 to 5 m/s they give for people without training. Knee: [Hager](https://udspace.udel.edu/server/api/core/bitstreams/b32bdaf6-65d6-433b-9ec7-0f850fbec1df/content), 51.2 of 59.2 mph. The slowest is also about the most accurate: [Venkadesan & Mahadevan 2017](https://arxiv.org/abs/1008.1442) | `Laws.Throw`, flown by `Skirmish.Fly` | Every hand throw and smoke round: rules, warning, picture and sound read `Grenade.At` | [Thrown by hand](#thrown-by-hand) |
| Getting away from a grenade | Upright he runs from it for the time that is left less the 0.8 s he needs to get down, at the running speed he has with his load. From a knee he first gets up, 0.7 s, and does the same with what is left. Lying he stays flat, or rolls once, 1.71 m in 1.2 s, if that puts something solid between him and it | The run: [starting and stopping on foot](#starting-and-stopping-on-foot). The fall: the [posture timing](#posture-timing). The roll: our own recorded rolls, because no study we found timed one | `Laws.Escape`, `Posture.FlatTicks`, `Laws.RollReach`, `Laws.RollTicks` in `Person.Dive` | Every warning before a grenade, shell or charge, and the forecast of a barrage | [Getting away from a grenade](#getting-away-from-a-grenade) |
| Running or crawling to cover under fire | He runs if the whole way takes no longer than the seconds that lying still for one burst would leave him just as exposed: 3.3 s × the share of a man lying down (0.31), less the time he needs to get up. Farther off he goes on his belly, which shows no more of him than staying does, and gets up for the rest once that pays. Someone pinned crawls too, also into the house he was sent to if nobody holds it against him | Exposed height by stance (`Laws.ExposedShare`); the run as for a grenade | `Person.CanDash`, `Laws.ExposedShare`, `Laws.Escape` | Every search for cover, and the way in through the door | `BehaviorChecks` (a trench 5 m away, run, pinned and hit); 3.4 m pays, 5 m with a leg wound doesn't |
| How far a blast throws a torn plate | The same push on every square metre, J newton seconds, gives a plate d metres thick the speed J ÷ (ρ × d). From there it flies and bounces like everything else that is thrown, without drag | Momentum, and free fall | `Laws.PlateSpeed`, `Debris` in `FieldEffects.cs` | Picture, and the sound of the first and the last one landing | Half the plates of a carrier land within 5 m and one in ten past 13 m. With a tank's rounds 11 and 31 m |
| How far a spark flies | Air slows it with the square of its speed: after t seconds a spark of v m/s is L × ln(1 + v × t ÷ L) metres away, L = 4 × ρ × d ÷ (3 × C × 1.225) for a grain d metres wide. It has fallen L × ln cosh(t × √(g ÷ L)). Steel has ρ = 7850 kg/m³. **By eye:** d = 0.3 mm. A search quotes a study with 0.06 to 0.8 mm for grains off a grinder, the page itself could not be opened. C = 0.7 is a sphere's at the speeds between | Newton's law of drag, integrated. Throw and fall are slowed each on its own, on average 0.3 m off a run in small steps with the drag of a sphere by Schiller and Naumann, 24 ÷ Re × (1 + 0.15 × Re^0.687) | `Laws.GrainReach`, `Laws.Coasted`, `Laws.Fallen`, `Laws.FallSpeed` | Sparks of hits on metal, of bullets and of salvage, picture only. The specks of a burst ride on its gas and keep their sizes | L is 3.7 m. A spark of 26 m/s is 7.3 m away after 0.9 s, it used to be 23 |
| How a vehicle's fire grows that starts in one place | With the square of the time, Q = α t² | [NIST GCR 09-921](https://nvlpubs.nist.gov/nistpubs/gcr/2009/gcr09-921.pdf) (α = .01172 kW/s² for a medium fire, burnt as such with heptane) and the design fires of NFPA 72. The fastest of their four classes, .1876, takes 163 s to the 5 MW of a car | `Spread` in `FleetEffects.cs`: a lost hull, and since 29 December the engine of one that still drives (`EngineFlames`), whose flames stand Q^0.4 as high and which burns on as the first seat of the wreck's fire (`Ahead`) | Picture | Half a minute until all of it burns, five times as fast as that, by eye: the wreck's whole fire is as much shorter than a real one |
| How often the flames over a fire surge | Flame frequency in Hz varies inversely with the square root of fire diameter in metres | Cetegen and Ahmed, Combustion and Flame 93 (1993), 157–184, as given and confirmed over many burners in [arXiv 1803.10400](https://arxiv.org/pdf/1803.10400) | [`Laws.Surges`](../Assets/Scripts/Simulation/Laws.Burning.cs) | `Stand` in `FleetEffects.cs`, picture only: how fast the film of a fire plays | 1.09 a second for the bed of 1.9 m the film was made over |
| How fast a loose cover leaves an opening | Gas pushes with P pascals over the first s metres, then escapes past the edge: v = √(2 × P × s ÷ (ρ × d)) for a steel cover d metres thick | Work done by a pressure, ½ × m × v² | `Laws.CoverSpeed` | `Shatter` in `FieldEffects.Craters.cs`, picture only: the two covers over the rounds in an M1's turret | 12.6 m/s for 14 kPa over half a cover's width and 12 mm |
| How fast a turret is thrown | Gas pushes on the whole ring, D metres across, until the gap round its edge is as large as the ring itself, which is after D ÷ 4: v = √(π × P × D³ ÷ (8 × m)). It turns because the push meets it beside its middle, ω = v × e ÷ k² with e metres of lever and k² = (b² + h²) ÷ 12 for its breadth and height. On the hull it is a rigid body on a hard deck | Work done by a pressure, conservation of momentum and spin | `Laws.ThrowSpeed`, `Toss` in `FleetEffects.cs` | Picture, and the sound of the landing | 14 to 31 m high, 3.4 to 5 s in the air, a third of a turn to four and a half, still after 1.2 to 3.2 s on the deck, over 200 throws of a plain box of a T-72's turret, worked out away from the game. Every one found its place within the 1.6 m of its deck |
| How high the smoke over a fire has climbed after so many seconds | The same plume law solved for height or elapsed time | Briggs, as above, eq. 1-22 | [`Laws.SmokeRise`](../Assets/Scripts/Simulation/Laws.Burning.cs), `Laws.SmokeTakes` | The head of the column over a wreck (`Blaze`) and the embers in it, picture only. The first burst carries the smoke to the top of its picture, from there the law goes on. They sink in the smoke at 1.5 to 4 m/s, by eye | 6.6 m after a second and 14 m after three over 15 MW in the 1.3 m/s breeze |
| How a plume thins as it climbs | It is a cone that looks alike at every height. Its width grows with the height z and its speed falls as z^−⅓. The same soot passes every height, so what the eye looks through falls as z^−⅔. Twice the fire gives twice the soot in a plume 2^⅓ times as fast, so it grows as Q^⅔ | Morton, Taylor and Turner, Proc. R. Soc. A 234 (1956), 1–23, plume from a point in still air | `Laws.PlumeThins` | `Blaze`: the picture of a wreck's column is drawn a second time, so many times as big from the same mouth, behind the first. The two openings of a wreck feed one such column | .53 of its darkness at 2.6 times the height |
| Small-arms strain, pinning and recovery | Accumulate weighted passes and drain with time | [Daniau, Storr and Nieuwenhuys](#strain-from-small-arms) | [`Laws.PassStrain`](../Assets/Scripts/Simulation/Laws.Strain.cs) | Fire, movement, orders, reports, preview, flinch, sound | Four passes at one per second, three-second refresh, staged houses and paired games |
| Who wins the fight for a place | Square-law strength with a third outcome where neither side holds more. At equal strength each outcome is equally likely | [Lanchester 1916](https://www.generalstaff.org/BBOW/LOV-DUP/Aircraft_in_Warfare_1916_small.pdf), § 27, p. 48: “the fighting strength of a force may be broadly defined as proportional to the square of its numerical strength”. As a chance instead of a certainty: [Hirshleifer 1989](https://www.math.fsu.edu/~mesterto/NewCourses/MAP5932/2016/PDF/PDF11/Hirshleifer1989aRatioVsDifference.pdf), p. 102, eq. 1 | [`Laws.Odds`](../Assets/Scripts/Simulation/Laws.Odds.cs) | Commander. Another squad stays home while it takes more from his chance at our headquarters than it adds to ours at his | 2,880 fights for towns with squads drawn by lot on `539278357`, five minutes on. Left free, the power fits as 1.90 and the 2 as 1.99, and a linear law does worse. The game's own answer in 2,217 fights of 480 new matches, said → came true: 4 → 9, 15 → 16, 25 → 32, 35 → 31, 45 → 40, 55 → 58, 65 → 68, 75 → 77, 86 → 81, 97 → 98 %. On a headquarters with a squad in it, 1,169 attacks in 480 one-hour matches: 7 → 25, 15 → 24, 25 → 35, 34 → 36, 47 → 43, 55 → 54 % |
| Odds of [storming a house](#storming-a-house) | At the door Lanchester's square law between everybody who fires at the windows and everybody inside, at most .82. From the roof our number against the square of theirs | Form: [Lanchester 1916](https://www.generalstaff.org/BBOW/LOV-DUP/Aircraft_in_Warfare_1916_small.pdf), § 27, p. 48. Machine guns by their [rate of fire](#rates-of-fire). The other coefficients are fitted to our own staged storms, no published success rate was used | `Laws.Storm`, `Laws.StormFire`, `Laws.StormSquad` in [Breach.cs](../Assets/Scripts/Simulation/Breach.cs) | `ForecastStorm`: the storm panel and `ForecastLanding` for a drop on a roof. The computer doesn't ask it | Door: 2,697 storms of 40 houses the fit never saw, 41 % promised and 38 % taken, each fifth within 6 points. Roof: 3,200 drops, 19 of 20 rows within 9 points |
| Strength in that law | Weight arrivals, gun vehicles and occupied quarters in infantry equivalents. Estimate unseen forces from relative distance to each yard | No published number. The same fights and 14,400 states of 320 untouched games: 0.31, 3.21, 4.07, 2.02 and 1.15 when all are free, which is no better on games it hasn't seen | [`OnTheWay`](../Assets/Scripts/Simulation/Laws.Odds.cs), `GunVehicle`, `Quarter`, `Unseen` in `Picture.Against` | Commander. In Conquest the four of a yard are also what a mortar crew is bought for before anybody has been seen there (`Purchase`) | Only what the army's own people reported goes in. Said → came true in untouched games: 2 → 1, 16 → 9, 26 → 16, 34 → 30, 43 → 37, 64 → 60, 75 → 73, 87 → 85, 96 → 93 %. Attacks on a headquarters in 573 Conquest matches of an hour, counting only the men sent: 17 → 13, 24 → 12, 30 → 26, 38 → 36, 43 → 44, 48 → 46, 55 → 49, 65 → 56 % (1,724, those the end of the match cut off counted as open). Two squads get in 13 times in a hundred, three 33, four 49, five 62. Half the men with the unseen on both sides, or guns as well, tells worse. In 80 other matches, on the last stop from minute 12 on 59 → 60 % (221). Before that both armies meet in the middle and nobody has been reported yet: 77 → 43 % (268). No gain from hurt men, houses, weapons or people near by. In 694 attacks with a crew in reach its shells hit 3.6 of a headquarters' guard |
| When a squad makes a last stand | It holds a block of a town that is ours, contested or still counts for us there, is reported under fire, has nobody of ours who can fight within rifle range (125 m), and more enemies are reported within that range than it has people. A gun vehicle counts as in the row above | No published number, the scale of the row above | [`LastStand`](../Assets/Scripts/Simulation/LastStand.cs) | The mark on the squad's sign and the squad sent to it. Changes nothing in the fight | 24 battles of up to 30 minutes, both armies: called 40 times, once for a squad that wasn't outnumbered. 28 of the 40 broke, half of those within 28 s of the call. Of 88 squads that were alone and outnumbered 53 were never called, because headquarters didn't know how many there were |
| When an attack sets out in Conquest | No squad goes alone, except a fit one that looks whether a stop is free while nobody of his has been reported anywhere. They go at once, unless the place falls sooner on average if they wait for a squad or an armed vehicle. A gun counts once its road time fits inside the wait and the march. Against headquarters only the men count. A place taken with chance p falls at try 1/p, so after (wait + way + (1 − p) × time from home) ÷ p. The way includes the fight, and whoever needs longer than from home is held up and not waited for. | Mean of the geometric distribution: [Introductory Statistics 2e, § 4.4](https://openstax.org/books/introductory-statistics-2e/pages/4-4-geometric-distribution), “the expected value of X … is μ = 1/p” | `Laws.Odds` in `Commander.Chance`, asked by `Mustered`, travel in `Commander.Due` and `Commander.DriveToAttack` | Commander | 240 Conquest starts of 45 minutes against a table of squad numbers with three minutes of waiting: 80 won, 57 lost, 103 open, margin +9.6 ± 4.4 %, dead 35.3 to 39.0. 1,200 earlier starts, before a squad could go alone: +3.2 ± 1.9 %, dead 43.1 to 41.6, on average 1.84 of 3 stops held where the table held 1.63. Said → came true when setting out, 1,203 of those attacks: middle 84 → 67 %, last stop 57 → 30 %. That stop is where his army gathers, and in 99 of 100 attacks nobody had been reported there yet. Adding the men a failed attack costs to the time changed nothing, 0.0 ± 1.5 % |
| Which risk the computer takes | It starts no attack in Conquest with less than one chance in nine, against twice as many men, and gives up one that has come down to that | Chosen, the only choice here | `Commander.Lost` | Commander | 640 more matches with the limits drawn by lot. One chance in 20, 9 or 4 for giving up and one in 9 or 3 for setting out: no difference (−1 ± 6 %). Counting the first wave the enemy must have by now cost 30 ± 7 % |
| How long a fight for a headquarters lasts | Three in four last longer than 140 s, every second one longer than 210 s | No published number. 955 such fights in the same 480 matches | `Commander.Stand` | Which squads are close enough to be called home, and what the plan of an attack counts for the fight | Quartiles 140, 210 and 420 s |
| Which men reported near a headquarters go in | Every second one from within 100 m, 28 % to 200 m, 5 % to 300 m, 1 % to 400 m, nobody from farther off | No published number. 212,120 reports in 48 matches, each followed for the length of his walk and two minutes more | `Laws.Eye.Clear` as the limit | How many of ours have to be at home | Counting every report instead emptied the attacks: 59 of 100 hours ended, 82 without |
| Which army to expect at a place | The one whose yard is nearest to it, between two equally near our own neighbour | No published number. Over the same ground whoever starts nearer is there first, and the yards are on the public map | `Commander.EnemyYard` | Which towns count as exposed, where guns, trenches and parked armour face, the far side for a ride, where drones look | Two, three and four armies from every corner of both maps |
| Whose headquarters an army goes for with three or four in the battle | By lot, each enemy as often as its yard can be reached in the same time: (1 ÷ way) ÷ the sum of all 1 ÷ way | No published number. A rule of play: with a fixed choice the same corner falls first in every battle | `Commander.NextRival` | The road in Conquest, drawn again once that army has gone home | 48 battles of an hour each, both maps, every one with its own start. Beaten southwest, northeast, northwest with three armies: 81, 0, 6 % with a fixed opponent, 4, 4, 85 % with the nearest, 35, 21, 56 % by lot. With four, southwest, northeast, northwest, southeast: 42, 50, 44, 42 % |
| Extra recruits from a convoy upgrade | The faster truck pays back its price after price ÷ additional stores per second. From then until the earlier of the forecast end and 15 single-truck intervals, multiply discounted seconds by the increase in trips per second and recruits per trip ÷ people in a line squad. No gain or no time after payback gives zero. | The existing 15-trip planning horizon is a game estimate. `TownPlan.Pay` integrates the same 770 s flag lifetime as the town plan below. The trip rate is continuous. | `Commander.PurchaseBid`, `DeliverySchedule` | Convoy upgrades only. Field trucks carry supplies and squads on the map. | `DecisionChecks` checks the payback boundary and bids as prices fall. |
| Covering relief on foot | The first protected gun can cover one squad on foot before contact, then one more per reported approach, up to the number without rides. Count a walk through twice the smaller of sight and town radius for each crossing. Between crossings allow one block claim (20 s) weighted by the visible fraction of that width. Multiply by the crewed weapons’ hits per second on infantry at a town radius and losses per hit. Allow up to two front blocks of defenders per crossing and at most one town’s four blocks in total. Only a funded, staffed mounted order earns transport credit. | Game estimate using [sight](#sight), `Laws.Hits`, `LostPerHit`, `Laws.MarchTime`, `Town.Seconds` and `Laws.Quarter`. Successive crossings, midpoint range and uniform claim locations are approximations. | `Commander.GunCover`, `Purchase` | Town Control purchases, all four armies | `DecisionChecks` compares midnight with daylight, one squad with two, and crew alone with riders. |
| Ground support from an IFV or tank | Cover one crossing with a damaging hit at a town radius. Take the greater of expected penetrating hits after aim time and the reliability of a ready missile that can arrive in time. Cap credit at the visible fraction of the crossing. The window ends when the target leaves sight or incoming hits per second × frontal damage per hit exhaust our durability. Average the IFVs and tanks in the public roster equally. For IFVs and tanks separately, the vehicle factor is own cover ÷ best cover any army’s vehicle of that class gives in daylight. The daylight best counts as exactly one vehicle. Price affects delivery time only. Only the first IFV earns separate infantry crossing credit. | Game estimate using [sight](#sight), [hit rates](#where-a-direct-round-lands), [armour](#kinetic-rounds-and-armour) and vehicle drive time. Fixed range, broadside target and frontal return are approximations. | `Commander.GroundCover`, `PurchaseBid` | Computer purchases | `DecisionChecks` compares day and night and sweeps the cost of each offered class with a fixed job and crew. |
| Which town a squad goes to | Whoever adds the most points until the end goes first. Points = pay × (chance ours − chance theirs ÷ number of enemy alliances) × 770 s × (e^(−arrival ÷ 770 s) − e^(−end ÷ 770 s)), as many squads together as gain the most for each | Largest marginal return first: den Broeder, Ellison and Emerling 1959, [Operations Research 7, 322](https://pubsonline.informs.org/doi/fpi/10.1287/opre.7.3.322), near the best plan and quick by [arXiv 2611.04370](https://arxiv.org/pdf/2611.04370). The chance is the row above | `TownPlan.Worth` and `Assign` in `TownPlan.cs` | Commander: towns, the trucks' trips, where the guns fire, where specialists stand | With swaps in pairs the best of all plans in 88 % of 154,081 decisions. Between four armies whoever shares by the number of enemies wins 64 of 96 mixed games against whoever counts every enemy's loss in full, +444 ± 60 points |
| What goes into that sum | A flag between the yards flies 770 s before it falls. One squad brings .4 of the pay where it takes two. Half of the men sent to a town count from the minute they should be there. A fallen man costs his side half a flag's pay ÷ 6 until the end | No published number. 96 games for the first and 80 for the second, both maps. 213 trips to towns with somebody of theirs in it: half arrived. 714 to others: half were sent on before | `FlagLife`, `RingOpenPay`, `GetThere`, `Worth` in `TownPlan.cs` | Commander | Without the price of the men 712 ± 117 points worse |
| How much an army that is behind may risk | The plan with the best chance to be in front at the end: expected lead ÷ its spread. The spread grows by 25 points per root second. An army in front takes no account of it, or it would sit still. Holding as many towns as the leader keeps the battle going past the goal, so an army that is behind plans at least 770 s ahead | [Skinner 2011](https://ar5iv.labs.arxiv.org/html/1111.0693), eq. 4 and 5: “A team's optimum long-term strategy is that which maximizes Z.” The 25 from 64 of our own games | `nerve` and `LeadSpread` in `TownPlan.cs`, `ForecastLeft` in `TownControl.cs` | Commander | Against the scripted player it is what gets the computer back into the match |
| What a captured supply truck's load is worth | Supplies = 20 × ammunition unloaded ÷ 120, the rate at which a convoy's shipment fills a truck. It unloads at a truck's own rate at the captor's nearest headquarters or forward base | The game's own exchange rate, no research needed | `BringLoot` in `VehicleCapture.cs`, `Shipment` and `Load` | Supplies, the radio log | `CaptureChecks.LoadHome`: the captured load comes home, is paid once and leaves the truck |
| From where one squad fires while the others go round | As far out as the squad makes out a man who fires from cover. Never closer than where it finds a man lying still in the open | The law of [sight](#sight). No published number for the choice: closer in both sides hit each other more often, farther out the squad fires blind | `Optic.Firing` and `Optic.Still` of `Laws.Eye`, `Commander.PlanFlank` | Commander, at headquarters and smaller bases and against whoever it meets on the way | 100.7 m. It used to be 62 m, and 95 m at a headquarters. From 127.4 m, where a machine gunner still finds him through his sight, the rest of the squad sees nothing: of 48 attacks on a dug-in company 16 came within 70 m, from 95 m it was 33 |
| How far out the others go round | Where nobody at the target makes out a man on his feet, or as far out as they are already if that is less | The law of [sight](#sight) | `Laws.Eye.Clear` in `Commander.PlanFlank` | the same | 130.9 m. It used to be 58 m, and 140 m at a headquarters. Both distances together over 192 Conquest hours against the commander with the old ones, both maps, all pairs of armies from both seats: 72 won, 60 lost, 60 open, 54.3 dead against 55.7. A dug-in company sees the attackers within 70 m in 58 of 96 battles instead of 67 and loses 6.9 men instead of 5.2 |
| What the way there weighs in a flank | A post or a way round costs as much as that many threats standing over it: the share of the walk that the expected fire adds | The price every walker already pays on his road | `KnownFire.Way`, `Commander.WayWatched` in `Commander.PlanFlank` | the same | With one reported rifle beside the way, the straight ways to the post and round ran 159 m in its sight at rifle range instead of 190 m, over 252 flanks |
| Where the vehicle stands that goes with them | Beside the squad it supports, a little behind, all the way in. A vehicle too late for the assault accompanies the nearest squad marching up from behind | No published number. A place of its own ahead of them brought nothing: 100.7 m, or as far out as its own sight finds men lying low behind cover (85 m from an AFV, 141 m from an M1) | `Commander.Escort` | Every attack | It used to wait ahead of the squads, 58 m from the target. Against the commander with all the old distances over 192 Conquest hours: 72 won, 66 lost, 54 open, 46.0 dead against 47.8. Of 144 dug-in headquarters all are attacked within 25 minutes, 130 from within 70 m. Riflemen get that close in 123 within 45 minutes, and in 82 of 96 with the vehicle at 100.7 m |
| Shouts, drone rotors and close warning sounds | Free-field level at listener minus local noise ≥ recognition margin | [Hearing](#hearing) | [`Laws.Hears`](../Assets/Scripts/Simulation/Laws.Hearing.cs), `Laws.HearingRange` | Squad and adjacent sentries, a warning of a vehicle, drone audio, incoming warnings, anonymous impacts and the enemy shouts your soldiers overhear | Quiet voice 17.3 m, rotor 35.3 m slant, local fire masks both |
| Engines out of sight | Scale ground engines from the moving tank reference by relative mix power. Use the rotor level in flight. After [spreading, absorption in air](#hearing) and screening, the strongest engine must exceed background and all other engines together by the detection margin | Tank and rotor sources under [Motion, wash and landing](#motion-wash-and-landing). [NZTA, fig. 2.7](https://www.nzta.govt.nz/assets/resources/state-highway-noise-barrier-design-guide/docs/noise-barriers-version-1.0.pdf#page=16) for a barrier just blocking the path. Bearing RMS 8.13° for low-pass noise from [Loiselle et al., fig. 3](https://hearinghealthmatters.org/wp-content/uploads/2023/03/Loiselle-Dorman-Yost-Cook-Spahr-AAS2011.pdf). Log₁₀ distance scatter 0.226 from [Anderson and Zahorik, figs. 6–9](https://www.frontiersin.org/journals/psychology/articles/10.3389/fpsyg.2014.01097/full). Laboratory errors stand in for outdoor listening | [`Laws.EngineDb`](../Assets/Scripts/Simulation/Laws.Sound.cs), [`Laws.HeardEngine`](../Assets/Scripts/Simulation/Laws.Hearing.cs), `LocatesEngine`, `PlaceEngine` | Once per second per squad. The marker must cover more than half the position estimates under independent bearing and distance errors. Beyond this limit a window sentry can still turn. A rotor in flight beyond it gets one call per flight for the estimated place, and no marker (`CommandPost.HearRotor`) | Tank at 8 m behind a wall, stopped truck, masking by impacts and own engine, no target until seen. At full load a lone Abrams reaches a quiet sentry at 802 map m on Foundry and 631 on Red Salt, down from 2,404 |
| Last reported position | [Chance of staying nearby](#last-reported-position) | 60 games to fit, 60 to check | [`Laws.ReportChance`](../Assets/Scripts/Simulation/Laws.Reports.cs) | Last fix, movement and search radius. Who stands against an attack: `Picture.Against` | Mean squared probability error 0.319 → 0.124 |
| A road in known fire | [A step costs its time and what the reported weapons take there](#a-road-in-known-fire) | [Bose et al., 2111.13912v2](https://arxiv.org/pdf/2111.13912v2#page=2), p. 2 and 4 to 6 (weighted regions). Hits, cadence, sight and the last report from the laws here | `KnownFire` (`Pace` a cell, `Way` a road) | Every road search on foot and on wheels, the road drawn for the player, everybody on his way every two seconds | Losses on the march in 40 whole games, 400 staged crossings of a street |
| Spoken orders, reports and responses | Words ÷ speech rate + response, rounded up to a tick | [Radio timing](#radio-timing) | [`Laws.MessageTicks`](../Assets/Scripts/Simulation/Laws.Hearing.cs), `Laws.OrderReaction` | Handsets, roll calls, contact reports, orders and garrison preview | A one-word call takes 0.60 s. A three-word call takes 1.40 s. |
| How shaken a voice sounds | Semitones above his own voice, and half his extra decibels, each against the step of the moment: 0 routine, 4.3 danger seen, 7.7 life at stake, 10 last moments. Decibels past ten count against it | [Radio](RADIO.md#how-shaken-he-sounds), five studies | `bank` in `Art/voices.py` | Which take of a line the game gets | 4,362 U.S. and Russian recordings: 714 of 2,116 danger calls reach less than half their step on average, 271 less than a quarter |
| How well a squad comes through on the radio | Start with carrier margin at the planning range. Apply two-ray loss, the worst hill on the path and the walls around the caller | [Bullington 1957](https://archive.org/details/bstj36-3-593), eq. 5 and fig. 3. [ITU-R P.526-16](https://www.itu.int/dms_pubrec/itu-r/rec/p/R-REC-P.526-16-202511-I!!PDF-E.pdf), eqs. 26 and 31. [ITU-R P.2109-2](https://www.itu.int/rec/R-REC-P.2109-2-202308-I/en), eqs. 1 to 9: an ordinary house takes 14.3 dB. [TM 11-5820-890-10-1](https://vehicularradios.tpub.com/TM-11-5820-890-10-1/css/TM-11-5820-890-10-1_18.htm): 5 to 10 km on high power, 10 to 40 with a vehicle's amplifier, here the low ends | [`Laws.Carrier`](../Assets/Scripts/Simulation/Laws.Radio.cs), `Laws.Hill` | The sound of a call, `SquadVoices.Link` | 3,248 calls sent in twelve Town Control battles between computers, 13 minutes each, on both maps. On foot outdoors half of them have 27 dB and one in twenty 20 or less, on Red Salt 24 and 19. Indoors nine in ten have 16, vehicles 27. `Laws.Hill` takes metres on the map and scales them itself. Until then a hill took twice as much: 0.8 dB on average on Red Salt, now 0.4, next to nothing on Foundry. Calls on foot on Red Salt gain 0.3 dB on average and 2.6 at most |
| House and stopping point of the tank in the guided battle | The house of the first town from whose windows a launcher covers most of the enemy's road, looked at every 4 m. The tank stops at the first place that stays in view for 16 m and where a standing tank is as good as hit: a missile keeps its aim over its effective range, a rocket needs a 75% chance under the law for direct hits. No farther than a rifle shot, so that house and tank fit one picture | The laws for direct hits and for looking out of a window, nothing of its own | `Ambush` in `Ambush.cs` | Guided battle, its card and `Lessons` in the editor checks | 96 battles of four armies on both maps, twelve starts each: every tank stopped, after 23 to 64 s |
| Enemy in the guided battle | Rebels, whose T-62 every launcher stops with two or three hits. Against a player's Rebels it is Russia | All 16 pairs of armies, 96 battles: the longest took 108 s, Russia against the U.S. | `Training.Rules` | Guided battle | The row above |
| Time to read a line in the guided battle | Words ÷ 238 a minute | [Brysbaert 2019](https://doi.org/10.1016/j.jml.2019.104047), silent reading of English | `Training.Nod`, the reader in the training scenario | The tick after a lesson, the check | A tick of four words stays 1.2 s |
| When a man on the side wall of a pickup holds on, and how far it sways him | Without a hand he tips once a push reaches half the breadth of his seat over the height of the weight on it: .26 of his weight along the truck, .11 across. His trunk swings .7 times a second | Tipping of a rigid body. Weight of head, arms and trunk at .626 of the way from hip to shoulder: [Winter's table](https://nbviewer.jupyter.org/github/demotu/BMC/blob/master/notebooks/BodySegmentParameters.ipynb). First swing of a seated man without a backrest: [Fairley and Griffin 1990](https://eprints.soton.ac.uk/408561/) | `Rider.Move` in `CrewView.cs` | Picture | No film yet. In 15.5 minutes of driving over both maps he would hold on for about half the time, in bends and while braking, never while pulling away |
| How a gunner's arms hang from his grips | Shoulder and grip stand still, and the elbow goes where the arm's weight takes it: 15 N at the elbow of a man of 80 kg. Turning his forearm costs 1.4 N m per radian, and his vest and sleeve keep the elbow 26.5 cm from the middle of his body. The fist is at rest bent back 35° and 7° to the small finger. Of a bar at a bad angle the wrist takes .32 and the palm .68, as he takes hold with the gun level. When the gun turns he keeps his hold and his wrist bends, by 17° to the thumb and 40° to the small finger; from there the bar slips in his palm, by at most 35°, and only then the elbow leaves its place | Weights and middles of arm, forearm and hand: Winter 2009, table 4.1. Wrist and palm: [Drury, Begbie, Ulate and Deeb 1985](https://stacks.cdc.gov/view/cdc/184881), p. 581, nine handle angles over 40°: .275° and .58° for every degree. Most slant: [Drury and Deeb 1986](https://stacks.cdc.gov/view/cdc/185012), p. 766. Turning the forearm: Falzarano et al. 2021, Front Hum Neurosci 15, table 4, taking it to be as stiff as bending the wrist. Fist at rest: O'Driscoll 1992, quoted in [Li 2002](https://sites.pitt.edu/~msrc/publications/2002/li_69.html). How far the wrist goes in daily work: [Ryu et al. 1991](https://doi.org/10.1016/0363-5023(91)90006-w). Vest and sleeve measured on the four armies' riflemen. How firmly vest and wrist stop, and the 25 cm a seat leaves an elbow before the door, are set by eye | `Settle`, `Lift` and `Fist` of `Performer` in `CrewView.cs` | Picture: every gunner, the loader of the SPG-9, drivers | Ten guns, before and after, level: elbows at the upright grips of the seven hatch guns stood 13 to 17 cm outside the shoulders and now stand 4 to 6, wrists bent 23 to 29° aside and now 4 to 14. Every gun from -10 to 60° and back in quarter degrees: an elbow moved by up to 16 cm between two pictures at a hatch gun, now by less than 1. The loader of the SPG-9 reaches up to the breech and still bends one wrist by 45°. In a truck's cab the elbows lay 15 cm from the middle of the driver, inside his vest, and now 26 |
| Arms at a window | Keep both grips clear of the chest by the depth of the chest plus the heel of the glove. Search the elbow circle only where the recorded bend meets the jacket or reaches behind the shoulder. Use the crew's arm weight and wrist stiffness above, plus a spring back to the recorded pose. | [Norkin and White, 5th ed., Appendix A, AAOS column](https://fadavispt.mhmedical.com/content.aspx?bookid=2124&sectionid=158980269) gives 60° shoulder extension and 80° each way for forearm rotation. The rearward component is a screen for extension, not a full shoulder model. Grip clearance uses 14.5 cm without a vest or 20.4 cm with one, plus 3.3 cm for the glove. Elbow clearance uses the smaller of chest depth and 17 cm. The sleeve uses the existing 62 mm contact radius. The spring to the take uses the vest stiffness by eye. | `Performer.FreeElbow`, `Performer.ElbowWork`, `Performer.FitHold`, `FieldView.ChestDepth`, `Performer.RestWeapon` | View only. Metres at unit stature, angles in degrees before conversion. | Window replay on the farm. The bare chest and glove test checks the final arm, including the rise and duck. Knees, loose hands and other gear still need separate checks. |
| Window frame | Project the rifle onto the two faces of the wall. Shift his weight sideways by the least distance that fits both ends in the opening, centring if too wide. | PortHalfWidth and Art/district.py (65 mm frame, 30 mm projection, 220 mm wall). KitRadius approximates the barrel envelope. | `Performer.WindowPivot` | View, metres | Held rifle at ±38° through a 1.04 m window in four armies. The mount takes priority at a fixed gun. |
| Shoulder sling | Carry the tube over the firing shoulder along an arc 4u(1−u) where u is the existing eased change of grip. Each hand travels around its side of the vest. | Upper arm length for lift and lateral travel, dressed chest depth for the hands. The arc and releasing at glove heel depth are visual estimates. | `Performer.Arm`, `Held.Step`, `Move` | View, metres | Four shoulder launchers through aim and withdrawal. Check the tail, pack, hand release and helmet in motion. |
| Magazine clearance | From the seated magazine and grip sockets, find wrist depth along the chest normal. Advance the weapon by any shortfall against vest depth plus glove heel. | Model sockets, ChestDepth and GloveHeel. | `Performer.ChangeWeapon` | View, metres | Kneeling reload with all four armies. |
| Knee under the sleeve | Project the elbow-to-palm segment perpendicular to the thigh and find the nearest point. Keep hip and boot fixed. The knee turns inward (away from the sleeve during reload) by atan2(overlap, radius of that point about the hip-to-ankle axis). | The existing sleeve and knee radii approximate soft surfaces. Turnout, elbow response and the 120 ms to change magazine grip are visual choices. | `Performer.UnderSleeve` | View, metres and radians | Compare the same window sequence for thigh overlap, foot motion and knee travel. Deep overlaps remain in transitions. |
| How far a soldier's knee and back go | A knee folds to 160° at most. Turned, the back shares it out: 8.9 of 56.1° between L1 and S1, the rest in the ribs. What the back cannot give, the hips do | Knee: 150 to 160° kneeling on the heel, [Hefzy et al. 1997](https://pubmed.ncbi.nlm.nih.gov/9731402/), and 157 ± 6° squatting with the heels up, Hemmerich et al. 2006. Back: [Fujii et al., ISB 2005](https://media.isbweb.org/images/conf/2005/abstracts/0012.pdf), MRI | `Performer.KneeFlexion`, `Performer.Waist` and `SpareBack` in `SoldierMotion.cs` | Picture, and the player checks `poses`, `terrain` and `units` read the same knee | The recorded kneeling poses hold 146 to 163°. The ranges of back, neck and elbow (150°) and the 540° a second a head turns at most are estimates |
| Where a man on the side wall of a pickup has his hips, sitting up, ducked or hit | As far inside the rail as it takes to bring his weight over it: 13 to 20 cm sitting up, about 23 ducked onto the bench. Hit, he falls from there to where something holds him: the spare wheel, the back of the cab, the next man's shoulder or his own knees | Centre of mass from the shares and middles of the body's parts, Winter 2009, table 4.1, in the same [notebook](https://nbviewer.jupyter.org/github/demotu/BMC/blob/master/notebooks/BodySegmentParameters.ipynb) | `Performer.Weight` and `Rider` in `CrewView.cs` | Picture | The rail reaches 88 cm out from the middle of the truck. The weight of all six lies 5 to 6 cm inside that edge while they sit or duck, at least 4 cm in the hardest turn and 11 to 16 cm when they are hit. It used to lie 9 to 23 cm outside. Seen from 24 sides without their weapons they show 2.02 m sitting and 1.66 m ducked, the hit rule counts 2.07 and 1.65 |

## Thrown by hand

`Laws.Throw` gives the speed out of the hand, `Skirmish.Fly` the way from there: free fall, bounces, rolling, until it
lies still or 4.5 s after it left the hand. Everybody reads the same legs through `Grenade.At`.

He tries the slowest throw first, then flatter and steeper ones, and takes the first that comes to rest within 0.8 m on the
right floor. He allows for how far it rolls on. Into a trench or at a man at a window he aims at the opening, because the
floor behind it is out of sight. The spread of 0.8 to 4.6 m is still set by eye. It now moves the aim, no longer the
place where the grenade lies.

After a bounce this much of the speed is left, and it rolls against this friction:

| Ground | into it | along it | rolling |
| --- | ---: | ---: | ---: |
| Road | .40 | .90 | .425 |
| Grass | .30 | .80 | .60 |
| Dug or churned earth, sandbags | .30 | .80 | .75 |
| Stone, concrete, plate | .48 | .53 | .425 |
| Boards | .384 | .687 | .425 |

Bounces: Hoek and Wu in the [Rocscience table](https://www.rocscience.com/help/rocfall/documentation/slope/materials/reference-tables/rocscience-coefficient-of-restitution-table-in-rocfall).
Rolling: Azzoni, La Barbera and Zaninetti 1995, in [their table](https://rocscience.com/help/rocfall/documentation/slope/materials/reference-tables/dynamic-friction-and-rolling-friction-coefficients-table), the middle of each range.
Both were measured on falling rocks, the nearest published thing to a small hard body on natural ground. Plate and boards
roll like the road, which is an assumption.

| Standing, on grass | speed | angle | first touch | lies still | top above the ground |
| --- | ---: | ---: | --- | --- | ---: |
| before, any distance | | | 1.0 s, at the aim | 1.0 s | 3.5 m of arc |
| 8 m | 6.5 m/s | 38° | 1.1 s, 5.6 m | 2.1 s | 2.2 m |
| 16 m | 9.8 | 42° | 1.55 s, 11.3 m | 2.85 s | 3.6 m |
| 24 m | 12.2 | 43° | 1.85 s, 16.6 m | 3.4 s | 4.9 m |

`BehaviorChecks.ThrowLaw` holds the law against five cases worked out by hand, among them 25 m on level ground at 45°
with 15.66 m/s in 2.26 s, and checks that nothing gains energy on the way. `Whole` and `Past` in the same file follow
throws at houses, bunkers and vehicles step by step: none passes through anything solid.

## Getting away from a grenade

What a warned soldier does follows from his posture and the time until the burst. He is down before it goes off if the time
allows that at all.

| Time left | Standing | moves | On a knee | moves | Lying |
| ---: | --- | ---: | --- | ---: | --- |
| 0.6 s | goes down, chest still 0.72 m up at the burst | 0 m | goes down, chest at 0.45 m | 0 m | flat |
| 1.0 s | down where he is | 0 | down where he is | 0 | flat |
| 1.5 s | runs, then down | 1.7 | down where he is | 0 | flat, or one roll |
| 2.0 s | runs, then down | 4.1 | gets up, runs, then down | 1.0 | flat, or one roll |
| 3.0 s | runs, then down | 9.4 | gets up, runs, then down | 5.7 | flat, or one roll |

These are a rested rifleman's. Load, wounds and tiredness slow him down as on any run. If the way straight back is blocked he
turns 48° to either side, then tries half and a quarter of the distance. Those steps and the angle are set by eye.

Rolling sideways moves a body by its girth for each full turn. The recorded rolls cover 1.71 m in 1.20 s, one turn for a
soldier 0.54 m thick with his kit. [Deck et al. (2025)](https://ijspt.scholasticahq.com/article/147064) write that "a quantitative
measurement for rolling does not currently exist", so this rests on our own recordings.

A man thrown over by a blast moves by another rule, `Person.Tumble`, which this one leaves alone.

## Starting and stopping on foot

Each step closes a fraction `1 − exp(−Δt/τ)` of the gap between current speed and the
soldier's available pace. This follows the sprint curve of [Furusawa, Hill and Parkinson
(1927)](https://doi.org/10.1098/rspb.1927.0035). We fit τ (`StartTime`) to the loaded rush
using the game's existing rise from prone. [Laing Treloar and Billing (2011), tables II–III](https://www.researchgate.net/publication/51710996_Effect_of_Load_Carriage_on_Performance_of_an_Explosive_Anaerobic_Military_Task)
timed 17 soldiers with 21.6 kg of equipment. Their prone starts averaged 3.20 s to 5 m
and 8.20 s to 30 m. The standing 5 m target of 1.75 s is a model estimate.
When a soldier steps aside for traffic, the integral of the same curve gives the
distance he can cover before the vehicle reaches him.

`FootBrake` uses the mean deceleration of the two trials in
[Chen et al. (2025), table 2](https://jhk.termedia.pl/pdf-189659-117141?filename=117141.pdf#page=5).
From 5.32 m/s the athletes stopped in about 3 m. Applying this to soldiers carrying
equipment is an estimate. `RunTransition` follows the published walk-to-run speed
([UK Ministry of Defence, p. 52](https://assets.publishing.service.gov.uk/media/6b119519aff8a57535c69787/Women_in_Ground_Close_Combat_Roles_Report.pdf#page=52)).
Fatigue depends on speed above [critical speed](#how-long-a-march-takes), whatever the gait.

## Hearing

For a one-metre source level L and real distance r, use `L − 20 log₁₀(max(1, r))` dB.
The inverse gives the quiet search radius. Use the infantry scale for distance, including height
for airborne sounds. A level at the ear must clear the listener's background by the margin below.
The model omits reflections and spectral masking. Calls across squads need an open path.
For engines, a wall or house screens the direct path once. The free-field radius is an upper bound.

For engines and helicopter rotors, [ISO 9613-1, eqs. 1–5](https://acoustic-toolbox.readthedocs.io/en/latest/standards/iso_9613_1_1993/)
gives `Laws.Air.DbPerMetre` for each octave at one atmosphere. For a path of r real metres,
`Laws.Spectrum.Transmission` sums each band's share of A-weighted power times
`10^(−α(f) × max(0, r−1) / 10)`. Apply this to each source before comparing it to the rest.
The first metre is already in the source level. Higher frequencies die away faster, so one
constant in dB/km cannot describe the whole path. The speaker uses that same sum, fits its
low-pass filter at the spectrum's RMS frequency and counts the filter loss towards the mix's
4 dB per 6 dB. It cannot reproduce every band independently.

The shapes from 63 Hz to 8 kHz are estimates. Use the [D6 and articulated dump truck, table 15](https://walcha.nsw.gov.au/wp-content/uploads/2024/11/10.2024.30-PAN-478772-355-MIRANI-ROAD-WALCHA-2354-16-DP756492-Acoustic-report.pdf#page=27)
for tracks and wheels, and the [EC-145, table 2](https://www.vastervik.se/globalassets/bygga-bo-och-miljo/kommunens-planarbete/detaljplaner/sjukhusomradet-kv.-lakaren-m.fl/samrad/utredningar/bilaga-4-helicopter-noise-and-the-acoustic-design-of-the-building-envelope-sweco-2022-10-06.pdf#page=3)
with IEC 61672 A weighting for rotorcraft. Only the relative band powers come from those examples.
The maps keep their existing assumed air day and night, 12 °C and 70% relative humidity on Foundry,
30 °C and 30% on Red Salt. The breeze moves smoke and varies the ambience. There is no wind
refraction, rain or changing humidity in this law.

| Sound | Old ground range | Inputs at 1 m and margin | In a quiet area |
| --- | ---: | --- | ---: |
| Unaided contact | 20 m | `VoiceDb` and `SpeechDb` for intelligibility | 17.3 m |
| Patrol rotor | 160 m | `Skirmish.DroneDb` and `DetectionDb` | 35.3 m slant, of which its 40 m of height take 10. 33.9 m along the ground |
| Anonymous incoming and impact cue | 30 m | Infer level from the old quiet limit and `DetectionDb` | 30 m slant |

- [ISO 9921:2003, pp. 7–8, A.1, A.3 and A.5](https://www.mahuilab.top/images/5/52/ISO_9921-2003.pdf#page=13)
  gives the very loud voice, loss of clarity at high effort and distance relation.
  Applying free spreading beyond the standard's short validation distances is an extrapolation.
  [NASA HIDH rev. 1, 2014, p. 440](https://www.nasa.gov/wp-content/uploads/2023/03/human-integration-design-handbook-revision-1.pdf#page=445)
  gives +10 dB for about 90% word recognition.
- [Poppinga et al., JRC 140692, 2025, §3.5, PDF p. 38](https://mail.euagenda.eu/publications/download/663767#page=38)
  gives 74–78 dB for a small rotorcraft, quiet 30–40 dB and detection +3–5 dB.
  Use the source midpoint and lower edges for quiet and detection. Treat these as broadband estimates.
- [Henry et al., ARL-TR-3477, 2005, p. 6](https://www.govinfo.gov/content/pkg/GOVPUB-D101-PURL-gpo5102/pdf/GOVPUB-D101-PURL-gpo5102.pdf#page=12)
  estimates 110 dBA for direct exchanges. Use that exposure while firing or within one firing gesture
  of a close impact. The duration is a simulation assumption. Ordinary alertness leaves hearing intact.
  Radio reception bypasses acoustic masking. The 22 m danger zone still limits incoming reactions.
  The anonymous cue level is a game calibration only. Hearing it never names a hidden source.

### Scout aircraft over a squad

- Idle squadmates follow the alert when one of them hears or spots a scout. A dedicated lookout tracks
  the aircraft every simulation step from first sight. The turn and lift happen during identification.
  `DroneInSights` holds the first shot for the existing `Person.ContactInterval` (12 ticks, 0.6 s),
  and the ordinary turn and readiness checks still apply. `IncomingDrone` projects its last displacement over the shot's existing
  flight time, and `MovingPattern` uses that one-step observation interval. Rifle elevation is the rise to the
  projected point divided by horizontal distance. A short flash reaches peak brightness in the picture containing
  the launch. Tracer cadence, shutter and colours are shared with ground fire.
- `ScoutDrone.Step` takes one camera sweep at an automatic watch point, then enters a circle on the near side
  with a linear speed ramp over the existing 3 s transfer. Patrol speed is half normal speed, leaving the other
  half for manoeuvre. An explicit hover stays put. The [Mavic 3E specifications](https://enterprise.dji.com/mavic-3-enterprise/specs)
  give ±0.3 m horizontal vision positioning accuracy. For the picture, split that envelope equally along and
  across the wind. Two smooth oscillations with periods of one transfer and √2 transfers avoid a repeated loop.
  The tilt follows their second derivative divided by gravity. The periods and speed split are animation choices.
- At play height `ThroughHouses.Scout` uses half the roster airframe diagonal to bound a depth test.
  Where an aircraft sample meets a farther surface, the two neighbouring samples take the field outline's
  dark and light contrast. This is a one-pixel legibility treatment on each side. No visible sample means no line.
- After a near miss, `ScoutDrone.Break` moves a scout sideways over one transfer and returns it over the next.
  Cubic smoothstep has peak acceleration 6d/T², so d = (g tan(max tilt) − orbit speed² / radius) T² / 6.
  For a shallow climb use the patrol camera's usual slope (height / orbit radius), about 6.2 m up for 6.5 m
  sideways. This is a flight animation choice shared by sight and aim. A new hover order cancels the lateral
  offset while letting the climb finish smoothly.
- The arms use the lens positions on the models and the in-flight patterns of the [X2](https://support.skydio.com/hc/en-us/articles/4410689128347-What-do-the-lights-on-Skydio-X2-indicate),
  [Mavic 3E](https://dl.djicdn.com/downloads/DJI_Mavic_3_Enterprise/20250916/DJI_Mavic_3_Enterprise_Series_User_Manual_EN.pdf#page=35)
  and [EVO II Enterprise, table 3-8](https://www.autelrobotics.com/wp-content/uploads/2025/01/EN_EVO-II-Enterprise-V3-Multi-rotor-Drone-User-Manual_V2.1.pdf#page=53).
  The Mavic uses the EVO's blink period as a proxy. Lens brightness is a rendering choice.
- Observation ends on loss. The picture carries the aircraft to the incoming round's contact time, then
  `FieldEffects.TumblingPiece` keeps its velocity under gravity. A 40 m hover gives about 2.86 s to flat ground,
  allowing half the frame height for clearance. `FallingScout` uses the hit roll to pick a motor facing the shot.
  With four equal masses at motor radius r, inertia about the tipping axis is mr²/2. Loss of one quarter of
  hover thrust gives torque mgr/4 and initial angular acceleration g/(2r). Integrate the existing smoothstep
  spool-down twice, then coast until impact. This inertia model, rebound and retaining the wreck through refit
  are visual approximations.

## Radio timing

Use 150 words/min, the pilots' measured rate in [Prinzo et al., FAA AM-10/18,
p. 14](https://www.faa.gov/sites/faa.gov/files/data_research/research/med_humanfacs/oamtechreports/201018.pdf#page=24).
This is a proxy for terse radio traffic. In the U.S. voice bank, 96 single-part acknowledgements
and 100 single-part contact lines without substitutions had medians of three words and 1.20 and
1.30 s respectively. Three words here take 1.20 s before response. The desk learns a report
first. The listener may then play a recording, defer it or skip it. Clip choice stays local.

- A signal or the end of a phrase costs a simple auditory response of 160 ms
  ([NASA HIDH rev. 1, p. 180](https://www.nasa.gov/wp-content/uploads/2023/03/human-integration-design-handbook-revision-1.pdf#page=185)).
  A channel reserves that keying interval. Several status samples can share an exchange.
- For a human commander the click supplies the instruction. With a working HQ or a wire,
  the leader acts after the signal response alone (four ticks, 0.20 s), even on a busy
  channel. The rest of the squad keeps its local reaction spread. This is a play choice.
  A base or relay ring improves reception for reports. Outside the ring the leader still
  has a handset. Jamming without a wire or loss of the last base restores spoken delivery.
  Fire missions, reports, sightings and computer commanders use the spoken timings below.
  The card confirms a direct order when the leader accepts it, even while the full
  roll call waits. The spoken reply takes precedence over other reports except hits
  and casualties. A recorded copy that cannot start within two seconds of the order
  is skipped. Waiting contacts expire with the sighting unless refreshed.
- Phrase lengths are protocol assumptions. A signal suffices on the yard net. Within one
  unaided sight range, use a short call such as “Three, move!” Farther out, “Squad three,
  move to Delta” takes five words and “Squad three, contact north two hundred” takes six.
  A personal receiver supplies identity. A relay or data link supplies position.
  A local data link needs only a signal. A reply such as “Copy” omits both address and fix.
  A shaken operator repeats the key word. The existing veteran perk applies to transmission.
- A local status needs a signal by radio, a word by voice or a repeat if masked.
  A sighting requires “Contact!” before relay, with no voice delivery past the hearing limit.
  A dedicated spotter keys the set and sends the word directly.
- [Dhrruvakumar and Yathiraj, 2021, pp. 245–246 and table 3, p. 249](https://publish.kne-publishing.com/index.php/AVR/article/download/7472/7217/9395#page=9)
  measured 627.23 ms mean and 199.34 ms SD for young adults responding to the meaning of a
  congruent spoken direction. Use this touchscreen task as a proxy for starting to act, counting
  from the start of the local command word. A personal receiver already carried the word, so
  deduct one word and wait at least one tick. Model an even distribution of width √12 × SD.
  Divide it into as many equal parts as soldiers, shuffle them once per order and sample
  each part once. The preview repeats the same seeded shuffle without changing state.

### Earlier spoken order and report checks

Compared with `d8b82e639` on Mono. Issue Move to a fresh line squad on level ground at
20, 60, 120, 180, 240 and 400 m from HQ. All 36 paired orders agreed between seats.
Seconds below are the mean of those six fixed distances per tier. The largest increase
to the leader was 0.10 s with the data link at 20 m, where the old delay was two ticks.
The last member in that case took 0.30 s longer.

| Set | Leader receives | Last member reacts | Reply at desk |
| --- | ---: | ---: | ---: |
| Voice | 1.77 → 1.47 | 2.57 → 2.37 | 3.53 → 2.00 |
| Personal | 1.15 → 0.93 | 1.55 → 1.43 | 2.30 → 1.47 |
| Data link | 0.61 → 0.40 | 0.91 → 0.90 | 1.23 → 0.80 |

Each match comparison uses the same seeds on both builds, both seats and both maps.
The error on the change is one standard error across paired seed means. For Town Control
at 4,500, use all six army pairings and ten complete starts (37001–37010), 240 games per
build. The first scheduled seed 37000 exposed an out-of-range route insertion during a
Red Salt pull-over. Replaced that whole seed on both builds. The failing start separately
finished with the driver fix `178bcb38d`. That fix is outside these comparisons.

| West wins | Before | After | Change, percentage points |
| --- | ---: | ---: | ---: |
| Town Control, 37001–37010 | 113/240 | 115/240 | +0.8 ± 5.1 |
| Holdout, 37100–37109 | 21/40 | 20/40 | −2.5 ± 11.5 |
| Breakthrough, 37100–37109 | 14/40 | 15/40 | +2.5 ± 6.9 |
| Breakthrough, 37110–37119 | 21/40 | 23/40 | +5.0 ± 9.7 |
| Breakthrough, both blocks | 35/80 | 38/80 | +3.8 ± 5.8 |

The first Breakthrough block fell below the 40–60% target on both builds. The second block
used the next ten seeds because the original baseline was outside the band.

Town Control lasted 36.35 → 35.95 min (change −0.40 ± 0.29 min). West's score margin
changed by −41 ± 152 points. Measure age from observation to desk acceptance, excluding
superseded and expired packets. Average the accepted ages within each seed first. The table
gives seconds before → after and the standard error of the paired change. Personal includes
all radio upgrades. Roll calls include acknowledgements. Scout means the whole scout team,
including members moving or under pressure, who cannot always report directly.

| Team | Contact, no set | Contact, personal | Roll call, no set | Roll call, personal |
| --- | ---: | ---: | ---: | ---: |
| U.S. line | 3.41 → 3.24 ± .02 | 2.30 → 2.39 ± .05 | 2.77 → 2.38 ± .02 | 1.75 → 1.59 ± .04 |
| Russian line | 3.35 → 3.25 ± .01 | 2.24 → 2.41 ± .04 | 2.72 → 2.37 ± .02 | 1.72 → 1.58 ± .03 |
| Chinese line | 3.39 → 3.22 ± .02 | 2.24 → 2.46 ± .02 | 2.73 → 2.37 ± .01 | 1.72 → 1.60 ± .03 |
| Rebel line | 3.37 → 3.24 ± .01 | 2.22 → 2.42 ± .03 | 2.69 → 2.39 ± .02 | 1.72 → 1.63 ± .03 |
| All line squads | 3.38 → 3.24 ± .01 | 2.25 → 2.42 ± .02 | 2.73 → 2.38 ± .01 | 1.73 → 1.60 ± .01 |
| Scouts | 3.95 → 3.28 ± .22 | 2.50 → 2.47 ± .07 | 2.48 → 2.20 ± .16 | 1.68 → 1.31 ± .06 |

Ten paired seeds contributed to each cell except scouts without sets, with four for contacts
and nine for roll calls. Across both kinds of radio provision, scout contacts took 2.66 → 2.52 s
(change −0.13 ± 0.06 s). A dedicated spotter with a clear channel takes 0.80 s.

## Field sound calibration

The reference is a rifle at 22 m horizontally with the listening point 29 m above the muzzle. The target in each band is −23.1 dBFS plus 0.30 times that band’s exposure relative to the rifle’s A-weighted exposure. The pressure pulse and recording share this scale. The relative distance gain is `(1 + (d/30)²)^(−1/3)` normalized at the reference range. Absorption uses one pole fitted at 4 kHz. The assumed climates are 30 °C at 30% relative humidity for Red Salt and 12 °C at 70% for Foundry. The mix, air assumptions and reference are playback choices.

Each heavy shot draws one recording for its entire flight to the listener. The chance of hearing the far microphone rises smoothly between 50 and 150 m of travel, independent of camera zoom. Playing both recordings together cancelled part of the first pressure wave.

The model supplies the positive phase duration T at the reference point. The leading wave crosses zero at T. The recorded body keeps its upper harmonics and the outdoor return. Its reference amplitude decays by 6 dB per 100 ms. The envelope rate varies linearly with T between 2.8 and 6.7 ms, from about 6.7 to 4.6 dB per 100 ms before environmental returns. Those endpoints, the 50 ms measurement window and the wreck level are listening choices. A 250 ms check measures crest and the falls at 100 and 200 ms.

The muzzle families use [Salomons (2024), tables I–II](https://doi.org/10.1121/10.0030301) for rifle, belt, heavy machine gun and the 25 mm proxy. Two M109 load values stand in for the howitzers. Other report references are the [120 mm data sheet](https://www.gd-ots.com/wp-content/uploads/2023/10/400002958-KE-W-A2-Data-Sheet.pdf), [30 mm, page 139](https://www.gichd.org/fileadmin/user_upload/Explosive_Ordnance_Guide_for_Ukraine__GICHD___Third_Edition.pdf#page=139) and [recoilless launch, page 136](https://www.gichd.org/fileadmin/uploads/gichd/Publications/GICHD_Ukraine_Guide_2022_Second_Edition_web.pdf#page=136). Suppression, ignition proxies, the mortar approximation, bullet strikes and structural collapse remain by ear. Bursts use the shared `BlastCharge.Scale` as their acoustic length in metres. The pass uses the bow-wave approximation in [Beck et al., 2011, page 7](https://sandiego2011.forensic-voice-comparison.net/4aSCa3%20Beck%20-%20forensic%20gunshot%20acoustics.pdf#page=7).

An engine loop that would lose more than 6 dB above 250 Hz, about where a laptop's speakers give out, is lifted there by a shelf until it loses 6, and keeps its full-band level (`BattleBus.Sound.ForSmallSpeakers`). The idling IFV's loop lost 15.9 dB, the tank's 10.6 and the truck's 10.8. What lies under 250 Hz drops by up to 1.6 dB for it. Both numbers are set by judgement, owner: sound. Check: `SpatialAudioChecks.SmallSpeakers`.

The recording families have a body resonance of `70 × 155 / nominal bore in mm` Hz. This is an artistic approximation for relative size. The underlying recordings supply the harmonics. The 122 and 155 mm guns share 2S1 and M109A6 recordings, separate from tanks. In `Art/Range.tsv`, a suffix such as `_03` denotes a numbered extract and the time columns are relative to that extract. The credits list the original source by number. Soil filters the top of the impact. Steel keeps the edge and adds short plate modes. These material filters and the 15 dB suppressed-muzzle adjustment are by ear.

For light weapons the positive phase T sets the peak of each octave's energy. The maximum of `x³/(1+x²)²` is at `x = √3`, so the low resonance is `√3/(2πT)` Hz. Its amplitude uses a 120 Hz reference by ear. A 17 Hz high-pass removes offset before true-peak control.

Long work by hand sounds only within 18 m of the picture's middle, from recorded takes (`FieldFoley.Takes`). First aid follows the treatment's own progress: cloth, the pouch once after a quarter, the strap after .55 and .75 (`FieldView.Dressing`), so it lasts as long as the job does. At a wreck and at a repair the next turn of the ratchet or clank follows 1.2 to 4.8 s after the last, short pauses oftener (`Fitting`), and sheet metal is set down when a stage of the wreck comes off. The pauses and levels are set by eye, owner: sound.

### Late echoes of heavy fire

The mix keeps `FieldAudio.Slope`, .30, of every difference in decibels. A gun that fires on counts as one source, so that holds for its exposure over a second (the Slow setting of a sound-level meter, IEC 61672-1): the first round is whole, at ten rounds a second each is 7 dB lower (`FieldAudio.Steady`). Before, a machine gun's burst was louder than the warhead that hit the hull.

Pressure waves (muzzle reports, blasts) and heavy hits on a hull are heard where the camera hangs, 0.9 m up for each metre of picture height (`FieldAcoustics.Above`). Only what stands in the line from there to the source holds them back (`Path.Pressure`). The walls of the building around the source or the listener always do. Everything smaller is still shaded at head height. Before, a hangar the camera looks over took about 6 dB off the hit that killed a truck behind it. The body of a heavy hull hit falls with distance by the same law as every other sound, with no second fade by zoom. Rendered at 60 m of picture, loudest quarter second: the hit −18.2 dB, the next loudest in that minute −22.8 (before: −22.9 and −22.8). Check: `SpatialAudioChecks.FieldReturn`.

While somebody speaks on the radio, only the background gives way: engines, muzzle reports, weather. Whatever strikes or passes keeps its level and covers the words (`BattleBus.Join`). The engine and tyres of the vehicle the player has picked are three times as loud as other vehicles (`FieldAudio.Attention`): 70 dBA at the ear for an MRAP at full pull against 99 dBA over a second for a rifle's shot leaves 9 dB after `Slope`. Rendered: the engine −34 dB, gun bursts −27, radio −25, a dud on the hull −23, a warhead on it −19, the loss of the vehicle −13, average levels over a quarter of a second.

The first shot of a fight, near or far, is 4 dB louder than those after it (`FieldAudio.Startle`), has a stronger pressure pulse (×1.5) and the same mapped reflections as heavy fire. Wind and motors dip by 10 dB for half a second, starting at acoustic arrival. A place within 165 m counts as one fight, over after `CommandPost.FightQuiet` without another shot. These are listening choices. An unseen gun opens a fight only when its round lands within 35 m of one of our units. An incoming round gives its direction to the nearest of the eight sectors already used by fire reports (`Group.Octant`). The player hears the distant recording for that weapon family. Neither range nor faction nor a position for echoes travels with it. Even when both endpoints are hidden, the incoming direction survives as a sector alone.

The game director proposed this single-scattering approximation for flat ground. In a short time interval the contributing ring has area proportional to its radius R. Outward and return paths each lose a factor of R² in energy. That leaves R⁻³, so the return level relative to the loudest 50 ms is `E − 30 log₁₀(1 + ct/(2r))` dB. Here t is seconds since arrival, r is the source distance in metres with a 20 m minimum and c is the field echo speed of 343 m/s. **E = −4 dB by ear**. This is a game model. The existing paths for walls and ridges supply separate local reflections.

For a visible heavy wall strike, the room survey samples the air 10 cm along the struck face normal. The contact itself still sets the direction, propagation time and cover. A visible heavy report can also reach the listener via a facade or slope. The direct sound and the late reflection both travel to the elevated camera. The model puts the reflector at the source height, so the last leg includes the height difference. A separate ray at head height measures cover. For legs a and b and direct distance d, the delay is `(a+b−d)/c`. Reflection strength scales with `max(d,10)/(a+b)` and the fraction of a 500 Hz Fresnel zone filled by the surface, with zone area `π(c/500)ab/(a+b)`. This single-bounce approximation uses projected facade area and sampled rises in the terrain. By ear, the mixer retains up to twelve paths from 0.3 to 1.5 s, capped at 0.18 before the send, with a low pass at `2400/(1+2 × delay)` Hz.

The initial blast masks quieter sounds by up to 10 dB, with an 850 Hz low pass at maximum effect. Recovery takes up to 1.36 s. The returns, radio and controls bypass this effect. The opening rush uses the picture's burning mass and fireball duration. Playback rate is the duration for a light vehicle divided by the current duration. Gain scales with the ratio of fire powers raised to 0.15, the same compressed power ratio as the reports. Its light-vehicle reference recording length (three seconds) and relative level are by ear. The existing fire loop continues while the wreck burns. The first and last visible wreck fragments use the picture's ground contacts. Where the renderer has no arcs, the wreck seed staggers two landings near the hull.

A fire's sound follows the megawatts it burns with at that moment (`FieldEffects.Burning`, `FieldAudio.FireLevel`). Taking a steady share of the heat to become sound, pressure grows with the square root of the power: a fire at a fiftieth of a burning car's 5 MW is 17 dB quieter than that car. Above 5 MW the mix keeps `Slope` of the difference, so 20 MW is 1.8 dB louder. The steady share is an assumption, and the level at 5 MW is the one every fire had before, owner: sound.

A lost vehicle, a falling building (both within a second's travel of sound) and a town that changes hands take 10 dB off everything else for half a second from the moment they are heard (`FieldAudio.Moment`, `BattleBus.Hearing.Hush`). It comes back with the recovery above. What sounds within 25 m of the place meanwhile belongs to it and keeps its level. All of that is by ear. A hull lost without a fire rings and vents pressure. A round that strikes within 0.8 m of the middle of a window breaks the pane, each once.

When a heavy round hits a vehicle in the picture, or one is lost there, everything that sounds outside the picture steps back by 10 dB. That is [half as loud](https://hyperphysics.gsu.edu/hbase/sound/loud.html): loudness doubles for every 10 phon, a rule of thumb. It falls in .04 s, stays until .5 s and is back after .9 s, times by ear (`FieldAudio.Contrast`). Incoming rounds, close passes, wrecks, the radio and the signals keep their level.

### A fight against the quiet street

While somebody shoots in the picture, engines, rotors, fires and the wind step back by the same 6 dB as everything else that steps back (`WideMix.BackgroundDb`). In the picture means within 0.7 of its height from the middle, at least 30 m (`FieldAudio.InPicture`). It takes less than a second, holds across the gaps between bursts for the 8 s a fire report counts (`Group.FireQuietTicks`) and eases off over four. The vehicle the player has picked keeps its level. The listening window below lifts nothing meanwhile. Guns are not turned down for a fight any more: the string of one gun follows `Steady`, and nothing else lowers it.

Measured on the game's own mixer outside Unity: Salt Market, six battles, 20 s each, loudness in dB weighted as in ITU-R BS.1770, over quarter seconds. Neither the radio nor voices are in it.

| Listener height | Quiet street | Gaps of the fight, quietest tenth | Its loud tenth |
| --- | --- | --- | --- |
| 40 m | −37.3 | −36.8, now −42.3 | −22.1, now −21.2 |
| 90 m | −39.0 | −38.3, now −45.6 | −25.2, now −24.1 |
| 150 m | −45.6 | −42.3, now −50.0 | −27.3, now −27.1 |

Before, the gaps of a fight were as loud as the quiet street. Four things did that: from a listener 83 m up the wind ignored gunfire, it was back a second after the last shot, guns lost up to 3.3 dB in a hard fight and small arms 3 dB more in a long one while engines lost 1.7, and the window lifted the street between two bursts. Check: `SpatialAudioChecks.FieldReturn`.

### The three worst fights from a wide view

From a wide view everything that threatens none of our units steps back by up to 6 dB, which is half the sound pressure (`WideMix.BackgroundDb`, one scale for everything that steps back). The step is `6 × smoothstep((span − 42) / (100 − 42))` dB for a picture `span` metres high: nothing at the zoom a battle opens with (`FieldCamera.Opening`), all of it where every report sounds from the far microphone alone (`FieldAudio.FarSpan`). It never exceeds 0.16 dB for a metre of zoom.

Three fights keep their full level. Each of our units counts once, with the radio warning rank (`CommandPost.Severity`) of its worst news: pinned or under fire now, or hit, shelled or lost within the 8 s a fire report counts (`Group.FireQuietTicks`). A fight's threat is the sum of these ranks within 150 m of a unit (`CommandPost.FightReach`). The worst is taken out with its units, then the next, three times. A report belongs to a fight if the gun stands in it or its round lands in it, so a hidden gun that fires at our people keeps its level and still has no bearing. With nobody in danger nothing steps back. Incoming rounds, close passes, wrecks, the radio, the signals, engines and rotors are never lowered.

A sound that is already playing covers the whole range in one second at most, so a fight that joins or leaves the three doesn't jump. The 6 dB, the number of fights and that second are game choices that nobody has listened to in a battle yet. The rules never read any of this. Check: `RadioChecks.Endangered`.

The listening window measures the strongest 10 ms RMS across consecutive audio blocks. It starts at unity and lifts quiet surroundings by up to 3 dB toward −20 dBFS RMS. The mixer uses the scheduled arrival of an audible heavy report to remove the lift up to 10 ms ahead of the attack. It holds for 0.75 s after a loud sound and reopens over 3.5 seconds. Speech suspends this lift. All these playback levels and times are mix choices.

The first quarter-second carries the pressure envelope above. From there the recording supplies the texture and its fade to silence. The authoring pass stores the late return at a reference 1/(20t) amplitude. `BattleBus.Voice.EchoGain` removes that reference and applies the distance law. The return cannot start above the body it follows, even far away. The check compares each 50 ms of energy from 100 ms through 1.3 s with the lowest previous window. A rise over 3 dB fails. Independently timed falling fragments are measured separately.

## Firelight

[Sandia SAND2005-7144, §5.1](https://www.osti.gov/servlets/purl/876525-1nTWWK/#page=15) gives 1300 K as a typical effective
temperature of a thick, sooty fuel fire in low wind. Take that as a black body for the whole family. Integrate Planck spectral
radiance against the [CIE 1931 2° observer](https://cie.co.at/datatable/cie-1931-colour-matching-functions-2-degree-observer)
from 360 to 830 nm in 1 nm steps. The Y integral times [683 lm/W](https://www.nist.gov/pml/sensor-science/optical-radiation/realization-candela)
gives 647.76 cd/m². This is a model of the flame's visible surface. Smoke, gaps and changes of temperature make real fires vary.
This is the brightness. The colour is
another matter: a thick fire is hot and cool in patches, and by Wien's law soot 100 K hotter gives two to four times the light, so
what stands around it is lit by the hottest of it. **Assumed, not measured for large fires:** 1850 K, the colour of a candle's
soot. At Y = 1 that gives linear Rec.709 (2.65, .611, −.011), and to an eye that has taken up .4 of its colour
(1.994, .766, .39) before AgX. The first try took 1300 K for the colour too, (2.80, .537, .278). AgX turned whole streets salmon
pink with it (film version 49e28c70).

A ball of radius R shows a disc of area πR² to each side. `Laws.FlameCandela` gives I = 648 πR² times the effect's strength.
R is in drawn metres, before any enlargement to keep small marks legible. A fuel ball takes what shines in
the picture of its film shown at that moment, and shines from the middle of that: `pack.py` measures both (`shines`) and
`FuelLight` reads them. So does each jet of burning powder (`Flare`). A burst takes `FireRadius`, and each opening of a wreck takes its share of `Laws.FlameHeight`.
For irregular flames use a disc of the same bright area. Count texels where 17 × green³ > 0.25 on the Body sheets, as in
`Tools/blast/pack.py`, and multiply their fraction by the square of that frame's span. Mean area gives a radius of
0.342 times flame height for the looping Flame and 1.65 m at unit scale for Flash. Peak area gives 1.15 m for Screen. Jet already carries its diameter. Openings, jets, smoke tubes and barrels use their film's own scale.

**A jet of burning powder** (`Flare`) leaves its opening at 320 m/s and reaches as far as the root of the time since then, as a turbulent jet that
starts does while its push stays the same (Hill and Ouellette 1999, *J. Fluids Eng.* 121, 93–101, [abstract](https://acnpsearch.tweb-dev.unibo.it/singlejournalindex/59250655)). In its simulation, seen from the height of the
battle's lens, it stands 14.3 m high after 0.1 s at unit scale and 16 to 25 m from then to 2 s, when its push is spent and hot smoke
climbs on. At scale s, lengths go with s and times with √s. It keeps its shape at first: up to 0.4 s it is 0.78 to 0.89 times as wide as high.
The film begins at 0.1 s. A jet of age t shows the picture of t + 0.1 s at √(t ÷ (t + 0.1)) of its size: 6 m after 0.02 s. Each picture of the
film gathers the light of 0.03 s, so that its tongues are streaks, as in any film of so fast a thing. The remains of a tank with covers in its roof take the place of the whole one in the picture in which the first jet leaves.

`IncidentLux` gives E = I max(0, n · ray) / d³ with ray pointing to the source and d its length, bounded below by R.
Loose ground catches firelight and lamplight as it does the sun's (`Sunlit`), by the scatter of its slopes. A fire a few metres high stands
7 degrees over the horizon 25 m away. Until 26 December the bare cosine left every ripple that leaned away from it with the moon alone, in
blue patches with hard edges among the orange.
A puff
of smoke without a film has no facing and takes I / (4d²), a sphere's cross section divided by its surface area. A cloud with one
(`Lit` and `CloudLight` in `Weather.shader`) takes I / d² times the share its film lets through from that side, shared out by the squares of
the direction as the sun's light is. What none of its four lights reaches lies open to below. Light from metres away changes little over
one picture, so its corners add up what comes from each of the six sides. Fires nearer to its foot than about half its width count as one in
their middle, and each fold has its own distance to that. The smoke on the way takes light off by
Beer and Lambert: the film's cover c around the fold gives an optical depth of −ln(1 − c) for a
third of the picture's width, **set by eye** as the depth of a cloud. Soot swallows what it stops. A white cloud hands it on, and light that wanders
like that fades by √(3(1 − ω)(1 − gω)) of the depth ([diffusion theory](https://engineering.tufts.edu/bme/fantini/research/diffusion-theory), μeff = √(3μa(μa + μs′))): .16 for a smoke screen, with
ω = .98 and g = .6 **assumed** for its droplets. Six fires at night cost nothing measurable this way (28 against 27 ms for
the smoke of one wreck in software at 1512 × 982). Asking all six for every pixel took 43. Add the lux from fire and
lamps before the cube root under [Sun and sky](#sun-and-sky). The share left of day and moon is (1 + E/G)^(−2/3).
The local colours share the rest in proportion to lux. The hand flare alone converts candela by
dividing by the square of the foot scale to match its compressed distance. Its pool still ends at `Laws.LightPool`.

**The lens holds the flame.** The brightest thing in a night picture is the fire. In nature a flame of 648 cd/m² is 391 times as bright as sand that
gets 20 lx from it (0.26 × 20 ÷ π = 1.66 cd/m²). Drawn by the cube root that also serves the lamps, the sand is 7.3 times darker. The films draw what `FlameCandela` counts of a
flame at a mean of 0.736 (`FlameDrawn`, measured on the Body sheet of Flame; Wreck gives 0.86; the film's `white` is set so that Flame keeps this mean). That fixes the ground: 0.26 × drawn = 0.736 × (L ÷ 648)^⅓. `Laws.FireLens` gives
the stops from there to how lamplight is drawn (`Laws.Lamplit`), at Foundry 2.7 under the moon and 1.2 at 10 lx of dusk, at Red Salt, whose night is darker, 1.6 and 0.4, none by day, when ground outshines a flame.
The lens goes there with the fires' share of the light on the ground, 1 − 1/A. ln A is the mean of ln(1 + E/G) over 48 places of the ground in the picture (`Firelit`).
So a small fire far off changes little. The six fires the shader gets count, lamps, white cores and hand flares do not. The lens follows
within 0.4 s, the time constant of rods ([Durand and Dorsey 2000](https://people.csail.mit.edu/fredo/PUBLI/EGWR2000/durandInteractiveTM.pdf#page=6), section 3.3; [Pattanaik and others 2000](https://kdd.cs.ksu.edu/Courses/Spring-2010/CIS736/Handouts/PaperReviews/Time-Dependent-Visual-Adaption-For-Realistic-Image-Display.pdf) fit 0.15 s), so one shot changes little.
From 13 lx on, lit ground stays above the shade of a house at noon, where a man still stands out. Moonlit ground beyond the fire gets darker than on a night without one.

Until 26 December the lens stayed set for the moon, then it followed the mean light of the ground as it does the hour (power 0.089). That drew the ground beside a wreck like
noon, half as bright as the flames. A steeper power, 0.5 by Tumblin and Rushmeier's revised operator (Barladian and others 2004), was tried from the flame down. It leaves vehicles 25 m from a wreck in the dark.

Since 27 December that power holds for firelight alone, from sand at 20 lx up and down (`Kindled`): what fires give is multiplied by ((1 + E/G) ÷ (1 + 20/G))^(1/6), and moonlight keeps what it had.
The cube root had made a street evenly orange. From 6 to 20 m beside a wreck of 4600 cd, 2 m up, the ground now gets 6.0 times darker instead of 3.4, where the light itself falls 32 times. Lamps keep the cube root.

<a id="light-from-tracers"></a>
**Light from tracers.** The 5.56 mm tracer mixture in use gave 132.3 cd·s in 3.92 s on a spinning stand, the mean of seven or more shots
([Csernica, Mansfield and Boman 2017, slide 18](https://ndia.dtic.mil/wp-content/uploads/2017/armament/Mansfield19420and19433.pdf#page=18)): 34 cd (`Laws.TraceCandela`).
**Assumed** for every rifle and machine gun, red or green; shells keep the light of the bead they are drawn with, 40 and 66 cd. While one picture is taken it flies on by
L = v t, so the light lies along that way with I ÷ L candela a metre. On a surface p metres beside the line that gives
E = I ÷ L × ((n · p̂) ÷ p × (s₂ ÷ r₂ − s₁ ÷ r₁) + (n · u)(1 ÷ r₁ − 1 ÷ r₂)), the inverse square law summed from end to end (`LineLux`): 5.7 lx under a round 1.35 m up at 500 m/s
and 60 pictures a second. The game's rounds fly at 350 to 1300 m/s. An eye adds light up over 75 ms (`EyeSums`), so the light of one picture reaches only as far as that share of it can be
told. The colour is the tracer's, .4 of it taken up as with flames. A bounced round takes its light along until it is spent. Until 29 December every tracer
was a flame of 5 cd in the colour of fire, at one point in each picture. Smoke and dust still take that. By day none of it shows.

**Light from muzzle flashes** stays as it is. The [Aberdeen Test Center](https://ndia.dtic.mil/wp-content/uploads/2012/armaments/Wednesday140073hennage.pdf#page=10) measured three weapons:
one or two pulses within half a millisecond, 0.0007 to 0.0023 lx·s in all. It doesn't say from how far. A rifle's flash here gives about 31 cd for a twentieth of a second, 1.6 cd·s, which would be right only
from 26 m or more. So it is already brighter than life, for legibility, and is not to be raised.

<a id="shadows-from-fires"></a>
**Shadows from fires.** Until 27 December the light of a fire went through houses, though the rules never lit a man behind one. Each of the six lights now has a
round map of 256 rays by 96 rings out to 64 m, the rings closer together near the light (r = 64 v²). Going out along a ray, it keeps the steepest slope (top − light) ÷ distance
so far. A place at height y and distance r is dark where (y − light) ÷ r is less. One map so serves the ground and every storey, without drawing the town again from each fire.
In the way stand houses, as high over each spot as in [Shadows of a town](#sun-and-sky), walls, wagons and trunks as in the rules, vehicles by their armour boxes, and men from hips to crown.
A flame of radius R behind an edge a metres away gives a half-shadow of 2R(1/a − 1/r) radians at r metres, to the sides and upward. What is nearer than R stands in the flame. The shadow of a hull part nearer than that sinks away, by R ÷ distance − 1 in slope (by eye), and is gone once the middle of the flame is inside it. The light of a wreck stands in the middle of what burns on average; what flares up changes its strength, not its place.
Fire inside a house comes out through the wall nearest to it and no other.

A house front that gets the share Ω/4π of the light sends ρ of that back by the cosine law, as a disc of its own area: E = ρ I Ω cos θ ÷ (π (d² + A/π)), halved, as on a sheet turned halfway to it.
**Assumed:** ρ = 0.3, between brick and pale render. Light thrown back a second time and light from the ground are left out.
A map takes 1.5 ms in Mono on one core of a server. A new light gets one at once. Otherwise the oldest in the picture is made again each frame, for men who walk. By day a fire reaches a few metres and mostly needs none.

<a id="lamps-on-vehicles"></a>
**Lamps on vehicles.** Each is drawn as its lens, a disc of 4 to 7 cm radius (measured on the models, rounded), and as the glow an eye spreads around it. Both stand out from the ground by the cube root above:
ground × ((1 + π L ÷ (0.26 G))^⅓ − 1). A lens of I candela and radius r has L = I ÷ (π r²). The glow is the veil of Stiles and Holladay, 10 E ÷ θ² (E in lux at the eye, θ in degrees, good from about 1 to 30°).
Lux and angle both fall with the distance to the eye, so at x metres beside the lamp it is 0.00305 I ÷ x² cd/m² from anywhere (`Laws.EyeVeil`). Nearer than a degree a real eye scatters more.
Candela are the geometric mean of the least and the most allowed: stop lamp 60 to 260, so 125, and rear indicator 50 to 500, so 158 ([UN Regulation 148](https://www.marklines.com/statics/unece/pdf_202004/R148e.pdf), 5.5 and 5.6).
Beacons by day, blue 120 to 1700, so 452, and amber 230 to 1700, so 625 ([UN Regulation 65, amendment 4](https://digitallibrary.un.org/record/538407/files/E_ECE_324_Rev.1_Add.64_Amend.4_E_ECE_TRANS_505_Rev.1_Add.64_Amend.4-EN.pdf), annex 5).
**Set by eye:** how far the glow is drawn (0.18 to 0.41 m, as before), how it fades to that edge, and the brightest a lamp is drawn. Share of that brightest, Red Salt, worked out from the law, not yet seen in the game:

| Light on the ground | 95,000 lx | 10,000 | 700 | 30 | 0.13, the moon |
| --- | --- | --- | --- | --- | --- |
| Red loading lamp, lens | .32 | .78 | 1 | 1 | 1 |
| Its glow | 0 | .003 | .02 | .15 | .70 |

**How much of the colour an eye takes up.** Viewers of a screen take up warm light only in part: D = 0.709 × (1 − 814 ÷ T), fitted to neutral whites on a display by
[Zhai and Luo 2017](https://library.imaging.org/admin/apis/public/api/ist/website/downloadArticle/cic/25/1/art00016#page=5), eq. 1. That is .40 for flames at 1850 K and .50 for lamps at 2700 K, (1.46, .904, .591) by Bradford's transform.
Their lights ran from 3000 K up at 270 cd/m², so both values are extended, and in the dark they may be lower still. CIECAM02 gives .66 whatever the colour, which made firelit sand look like day.
Until 26 December both had a third, by choice, and flames two thirds where they were alone.

For the picture, fade smoothly from I / d² = 1% of G to 0.5% (at most 0.33% and 0.17% change in brightness).
Cull against that same sphere at the frame edge. Rank peak light reaching the picture times pool width, limited by
the field of view. Keep six, enough for two carriers each with two openings and a jet. Three lose half the light
of six equal flashes, or 21% of their brightness where they dominate. As an offline check, a Union IFV's 5.49 m
ball shines most at .35 s, as a disc of 2.4 m radius 5 m up. That is 11,600 cd and 69 lx on level ground 8 m away. Its two
steady flames give 38 lx there at mean flicker on the perpendicular bisector. `MoteContactChecks.BurstMotion` checks area, cooling and ranking.

A tank round or missile that goes off on armour also has a white core. Take a black body at 2600 K. The same integral gives
8.3 million cd/m², about 12,800 times the flame. Its radius is that of the texels where 17 × green³ > 4 in the Strike film, 1.0
to 1.3 m at unit scale through 82 ms, so 1.3 m, times the film's .55 and the round's own scale. The film's peak falls
17, 9.9, 7.5, 4.4 at 11, 39, 82 and 137 ms. Brightness goes with the cube root of luminance, so luminance goes with its cube
and `Laws.CoreCandela` falls by e every 33 ms: 16 % is left at 60 ms, 5 % at 100. A 1.6 m² disc gives 13 million cd,
93 klx at 12 m facing it, against 102 klx at noon in Red Salt. Its colour is the lamp's (2700 K).
**Set for play:** the core is scaled by G / 102 klx, so at every hour it adds the same share as at that noon. At its real
strength each hit at night would turn the whole picture white. Autocannon hits keep the flame alone, because several white
flashes a second are a hazard to people with photosensitive epilepsy.

**A dart on armour** (`Solid`) burns nothing. What shines is steel that sprays off the plate, white hot at the same 2600 K. A drop loses its heat by
its glow alone, three times as fast as a plate of its thickness (`Laws.Radiated`), and its light follows Wien's law at 555 nm
(`Laws.MoltenLight`). For the finest drops, 0.02 mm **by eye**, 8 % of the light is left after 8 ms, 1 % after 16 and 0.1 % after 33: a flash of one
or two pictures. The first picture after the hit shows it whole, because it stands for all the time since the last one. The flash is as large as that of
a round that goes off, by the round's size, then its cloud is grey dust without fire. Autocannon rounds draw their flash and light nothing around them.

## Hand flare

A white M127 opens 200–215 m up, falls 2.1 m/s and burns 25 seconds
([US Army FM 3-05.70, 2002, §19-19](https://www.equipped.org/FM3-05.70SURVIVALMANUAL.pdf#page=195)).
Take the lower opening height and the 90,000 cd minimum
([Mainiero, Picatinny Arsenal, 2016](https://www.army.mil/article/174528/improved_m127a1_handheld_signal_from_picatinny_greatly_illuminates_the_battlefield)).
The ground receives `E = I h / (h² + r²)^(3/2)` lux
([Van Bommel and Rouhana 2019, p. 64](https://www.docs.lighting.philips.com/global/lighting_university/eBook/Dec2019/Theory-of-light.pdf#page=64)).
Solve for r at the full moon overhead (`Laws.Moon`)
([Vallado 2022, table 5-1, as implemented by CelesTrak](https://github.com/CelesTrak/fundamentals-of-astrodynamics/blob/main/software/python/src/valladopy/astro/celestial/moon.py)).
At 1 : 4, the star opens at 50 m instead of 32 and sinks at 0.525 m/s instead of 0.8.
At full output the radius changes from 88.3 m at opening height to 83.9 m at the final height.
Its white star has the colour of a lamp, and the lens does not close for it as for a flame: it is there to light the field.
The old radius was 32 m for 20 seconds. `Laws.LightPool` supplies the order preview, exposure and shader cutoff.
The existing ignition and fade curve scales intensity. A roof or smoke can still block the light.

## Last reported position

[Frost and Stone 2001, pp. 4-2–4-3](https://static1.squarespace.com/static/66df04513496457821598763/t/6799a10d0dfa7e33f9578e39/1738121487706/Review%2Bof%2BSearch%2BTheory_Advances%2Band%2BApplications%2Bto%2BSearch%2Band%2BRescue%2BDecision%2BSupport_2001.pdf#page=41)
use the probability inside a search circle and distinguish drift from uncertainty.
Stops and turns make a circular normal error model a poor assumption here. Fit the
[log-logistic curve, Ashraf-UL-Alam and Khan 2021, p. 718, eq. 8](https://www.naturalspublishing.com/files/published/e85lzfzh29l933.pdf#page=4)
to presence at the time of interest, including returns. Use `P = 1/(1+(t/median)^shape)`,
seconds since the observation including transit, and `x = radius / reported class speed`
in map units. [`ReportSpread`](../Assets/Scripts/Simulation/Laws.Reports.cs) gives the median and shape for each
activity. Keep the marker while the chance within close sight (`Look.Close`) exceeds half. Keep its last timestamp so a delayed
packet cannot restore it. A live witness is separate. For an approach, subtract the
gap to the reported position from the search radius and sum the remaining chances.
For a mortar group, ask at the predicted impact tick. A loss counts as a report of
whoever caused it, stopped, on foot if people were hit and a vehicle if a vehicle was.
The commander sends no driver within `Skirmish.ContestRadius` of it while the chance
exceeds half, unless a squad with the place in view has since stood there undisturbed.
The staff remember a weapon while it probably remains within its reported reach of the
last position. After the marker fades, the same undisturbed squad clears that position.
A confirmed surrender clears it immediately. Fixed sites use ownership reports and
public collapse.

A roll call, a direct call and a drone frame update the same map with the time of observation.
The shooter reports a missing or oldest fix independently of his aim. A missed shout takes the
time to say it, then he can try again. A drone sends one frame per sweep over the existing radio.
A witnessed death withdraws the fix with the witness’s report, including slower fixes still in
transit. A death behind cover gives no update. Quiet lookouts face the nearest remaining marker
without extending `Sighting.ReportLife` for fire.

A marker also goes once one of ours within close sight of it (`Look.Close`) looks at the place, would see a man
there and sees nobody around it (`Look.Covers`, `Skirmish.Abandoned`). Terrain, walls and smoke count as in any look. A
window's marker takes somebody on the same floor of that house. It goes with his next report, so headquarters learns it
no sooner than anything else, and only for a marker nobody has confirmed for `Sighting.ReportLife`.

| Report | Checks at 10 s | Predicted / found within 4 m | Within 10 m at 30 s |
| --- | ---: | ---: | ---: |
| Foot, stopped | 4,235 | 75 / 62% | 46 / 46% |
| Foot, moving | 19,327 | 15 / 13% | 11 / 13% |
| Window | 12,307 | 94 / 94% | 85 / 88% |
| Dug in | 139 | 94 / 91% | 85 / 78% |
| Vehicle, moving | 4,389 | 18 / 10% | 16 / 11% |
| Vehicle, parked | 3,306 | 93 / 88% | 76 / 68% |
| Indirect gun, stopped | 135 | 77 / 82% | 58 / 55% |

On `70226ad2c`, sample fresh non-medical contacts every 5 s in Town Control, both maps,
six faction pairs. Fit 42,792 reports (seeds 6831521–6831580) by least squares over ages
2, 4, 5, 10, 15, 20, 30, 37, 45, 60 and 90 s and radii 4, 10, 17, 30, 36, 60 and 75 m.
Choose shape from 1, 1.5 and 2. Pool sparse trench observations with posts. The table
checks 44,071 other reports (6831581–6831640), ending follow-up at match end. A loss or
withdrawal counts as absent. Against the old 37 s cutoff, mean squared probability error
fell by 0.195 ± 0.001 across 2,984,814 comparisons. The 12 m marker radius was absent
from the fit grid. Across 426,402 checks at that radius, wrong decisions to keep or drop
a marker fell from 33.84% to 17.43% (−16.41 ± 0.26 percentage points). Each report was
followed separately even if another arrived. Uncertainty is one standard error grouped
by match. Radii beyond 75 m and medians beyond 90 s are extrapolations.

At 4 m after 10 s the estimate runs high by 13.2 ± 1.3 percentage points for stopped
infantry and 8.6 ± 0.6 for moving vehicles. Multiplying the odds of absence by
`1 + c/x` with one shared `c` (0.23 s fitted on the original 60 games) left errors
of +10.0 and +4.8 points. Fitting only these two cases gave 0.756 s but put walking
infantry 2.8 points low and stationary guns 17.1 points low. Neither correction is used.

`4fe3a9c59` repeated 240 Town Control starts from `70226ad2c` (seeds
38701–38710, both maps, all six pairings in both seats). West wins went from 105 to 109
(+1.7 ± 3.1 percentage points). Deaths fell from 92.0 to 86.2 per match (−5.8 ± 1.0),
mostly on Foundry. In the timed modes (7001–7040 on both maps), attackers won 25 then 28
of 80 in Holdout (+3.8 ± 7.9 points) and 34 of 80 both times in Breakthrough (0 ± 6.9).
These errors group paired differences by seed. No outcome entered the fit. Skipping
desk scans until the earliest median (`768b4127c`) preserved scores, deaths and neutral
time in 80 paired 12-minute games.

## How long a march takes

For a mixed move, `Skirmish.PlanRides` compares the direct `Laws.MarchTime` with
the walks to and from the carrier and `Group.RideTime`: `VehicleSpec.DriveTime`
over the road the driver takes (`Routes.RoadCost`) and `Group.TransferSeconds`.
The straight line serves only to leave out rides that could not win. On three maps it
promised 18, 22 and 43 s for drives that took 27, 24 and 64 s; the road promised 27, 27 and 77 s.
They get out at `Skirmish.DoorStop`, the nearest place to their own with room round
every door, and the vehicle goes on to its place. A whole squad must fit. Within one
ramp opening of a tie the squad walks, since the ramp can already open during
the approach. This is a choice for steady aiming. Shift orders a run.

For n new riders the last climb ends after (n − 1) sill intervals plus one
passage, with two parallel lanes on an open bed (round the intervals down
after dividing by two). Include opening at pickup and the slower of closing
or receiving the departure order. The driver opens up at the halt without another order. Allow for
opening, (n − 1) step intervals and a final passage. On a truck the men rise and
walk down the benches during opening, nearest out first. Each seat can delay
the remaining queue. The estimate assumes consecutive seats and a clear
door. It does not predict traffic, late reports or a straggler. The commander
asks the same `Group.RideTime`, over any distance, and counts a squad as there
once it stands in the first block of the town. The helicopter allowance is unchanged.

**Simulation check, 20 Hz.** Median seconds across four approaches per case
on flat ground, U.S. vehicles, seeds 1–4, 90 m drive. Boarding starts at the
order, 6 or 40 m from the door, and ends when everyone is seated. Exit runs
from rest to the last team resuming its walk. The time between seating and
first motion was a further 4.9 s on this course, including dispatch and turning.

| Carrier | Riders | Board from 6 m | From 40 m | Exit after halt |
|---|---|---:|---:|---:|
| Bradley | 6 / 3+3 | 7.5 / 7.1 | 20.2 / 18.4 | 6.6 / 7.0 |
| MaxxPro | 6 / 3+3 | 7.5 / 7.1 | 20.3 / 18.4 | 6.6 / 7.0 |
| Truck | 6 / 3+3 | 8.2 / 7.8 | 21.5 / 19.3 | 8.9 / 8.9 |
| Truck | 6+3 / 6+6 | 9.7 / 11.0 | 22.0 / 23.1 | 8.9 / 9.0 |

First winning click in a 1 m sweep on the flat test map (seed 17), six rifles
6 or 40 m to the side, aiming straight ahead of the carrier. Road access,
radio coverage, fatigue and the assigned posts change these distances.
Transfer alone for the same 90 m drive replaces the old 15 s allowance.

| Carrier | Beside | 40 m away | Transfer for six |
|---|---:|---:|---:|
| Bradley | 124 m | 185 m | 13.35 s |
| MaxxPro | 90 m | 150 m | 12.95 s |
| Truck | 91 m | 158 m | 15.45 s |

[Solomonson and Kerr (2015)](https://digitalcommons.wku.edu/ijesab/vol12/iss1/41/)
measured critical speeds of 3.85 m/s unloaded and 3.11 with an 18.63 kg vest in seven people.
The game fits `CS = 3.85 − .04 × kg` to those means and uses a common 200 m reserve
(they measured 200 m unloaded and 226 m loaded). The 25 kg field load is a game assumption
beyond that sample. Kit appearance carries no weight data. This puts CS at 2.85 map m/s.

Each step, `Person.ConditionStep` gives `Laws.FootEffort` the speed actually walked or run.
Each metre beyond what CS covers spends 1/200 of the reserve. At a constant 5.43 m/s the
reserve lasts 77.5 s. The existing slowdown of up to 30%, run taper, quiet breaks and
exhaustion above 91% spent all still apply, so that is a fixed-speed example.

After t seconds at rest, the share of each effort still to recover is
`.30 exp(−t/15) + .70 exp(−t/600)`. This game fit uses the cycling observations in
[Weigend et al., table 3.2, p. 13](https://arxiv.org/pdf/2108.04510#page=13).
It restores 29%, 43%, 58% and 74% after 30, 120, 300 and 600 s. Applying that curve
to running is an estimate. Below CS, each step scales recovery by the spare fraction
`1 − speed/CS`. The LAN fingerprint includes the fast part so repeated stops keep
the slow part of earlier efforts.

`Laws.MarchTime` and `Laws.MarchReach` invert the same distance curve. Starting from
`top = .895 × squad speed`, pace is `top × (1 − .30 × fatigue)`. Above CS, excess pace
decays exponentially with time constant `200 / (.30 × top)`. Below it the forecast
uses the starting spare fraction and a fresh 30/70 split to approach the lesser of
top and CS. Reports only carry total fatigue. Individual breaks and runs are outside the forecast.

The .895 allowance for starts, bends, slopes and closing up comes from 1,193 quiet
march trips by eleven squad types, timed until half the squad arrived. The table and
errors below describe the previous fixed-rate fatigue model. The new forecast has
only been checked for inversion across the roster so far.

| Way | of top speed, Foundry | Red Salt | by the law |
| --- | ---: | ---: | ---: |
| 40 to 100 m | .884 | .871 | .87 |
| 100 to 200 m | .874 | .859 | .85 |
| 200 to 300 m | .829 | .824 | .81 |
| 300 to 400 m | .756 | .752 | .76 |
| 400 to 500 m | .699 | .691 | .71 |
| 500 to 600 m | .664 | .660 | .68 |

The ground hardly tells: the way round is 1.5 % longer than straight on, slopes cost 0.1 and 1.4 %, and 11 and 5 % of it is road.
Checked in 96 battles of the computers, 6682 forecasts for squads out of contact, by how tired they last reported to be: at 100 to 200 m
half of them are off by less than 10 s (.76 of top speed: 17, top speed: 31), at 300 to 450 m by less than 21 (40, 76). Under
fire they take longer than anybody can promise. A run isn't in it: over 40 to 100 m it is half as fast again, over 300 m no faster.

Who asks: rides, the home guard, forming up, the plan for the towns, a crew on its way to an outpost, fitters and doctors, and
known fire, which takes the average over the whole way for a rested squad.

## A road in known fire

A road through ground of different cost is the
[weighted region problem](https://arxiv.org/pdf/2111.13912v2#page=2) (Bose, Esteban, Orden and Silveira, p. 2): every
region has a cost for each metre in it, and the best road has the smallest sum. Keeping out of observers' sight is its
oldest special case (p. 6). Here the cost of a metre is its time and what the weapons a side knows of are expected to take
there, in the same unit:

`cost = time × (1 + Σ hits a second × chance it is still there × what a hit takes × the time a unit lives)`

- **Known** is what the side's own people have reported, with its age. The computer and the player's squads ask the same desk.
- **Hits a second** come from the rules' own chances and cadence (`Laws.Hits`) for a target in the open at that distance. A
  hull is asked for the plate it turns to the weapon.
- **Still there** is the chance that it has stayed within 8 m of the report until he can be there (`Laws.Staying`).
- **What a hit takes**, as a share of his unit. For infantry, divide [`Laws.LostPerHit`](../Assets/Scripts/Simulation/Laws.Fire.cs) by squad size. The 40 calibration games had
  50.6 dead for 156 hits, because most of the wounded are treated in time (0.46 before first aid).
  A hull loses its repair price for every point of damage, and with the last one all it was still worth.
- **The time a unit lives** turns loss into seconds. An army's supplies replace what it loses, so on average a unit lasts as long as
  its army takes to earn itself again: the price of all its ready units ÷ supplies a second, 830 s on average over 60 games. Charging
  the whole army's income to one unit instead makes every second about as many times too dear as the army has units.

Nobody can lose more than his unit, and the second weapon takes from what the first has left. So the fire on a whole road
levels off: `life × (1 − e^(−fire ÷ life))`.

**The map.** Cells of 4 m, each asked at its middle, or at the nearest place to stand if a house covers that. One sight line
for each weapon and cell, traced when a search gets there and kept until a wall or crater near it changes. Over 20 games the middle was
as good as the mean of four points: roads that cost 200 to 205 instead of 291 m of quiet road on foot, 563 to 603 instead of
803 on wheels.

**When it is asked.** The shortest road comes first. If the known fire on it makes it more than an eighth dearer, a second search counts
that fire, and he takes its road if it saves an eighth. A road along eight directions on a square grid can be 8 % longer than the best one
([p. 5](https://arxiv.org/pdf/2111.13912v2#page=5)), so a smaller difference says little. It is worth little too: over 8 games the roads
round the fire saved 48 % of the loss expected on the shortest ones, and those turned down by this rule would have saved 5 % more.
Whoever is on his way compares every four seconds on foot and every two on wheels, and looks for another road when the rest of his has become an eighth dearer than he
reckoned with. Once on a detour, a walker changes again only if the saving after that eighth also pays for the extra walk
round the fire and the part of his braking distance lost in the turn. Each stride adds its length less the decrease in
straight-line distance to the order. The turn costs
`Laws.FootStopDistance(speed) × (1 − cos θ)` for the angle between the stride and the proposed first leg. Both are metres
of quiet road, the same unit as `KnownFire.Way`. Another detour carries the walk forward. A fresh route starts at zero.
This keeps reports from successive windows from sending a squad round and round. A hurt squad of the computer's waits in cover until the straight way home is clear of reported fire. Sent off as soon as
its road round the fire was quiet, hurt squads went back too readily: in 128 paired battles of three and four armies 0.30 ± 0.09 fewer armies
were beaten.

**A squad in stealth** also counts whoever may notice it, armed or not. Each reported unit that could make out a crouched man there costs
as if the squad's whole worth were at stake once in every `Laws.SearchTime` (3.4 s, the shortest search in the [law of sight](#sight)). That a noticed
squad has lost its purpose is our own rule. Over 144 starts towards a reported tank with a rifle squad beside it, half by night and half in a
town by day, this road, the search time and the raid team's field craft together brought squads unseen within 60 m far more often than
before (33 → 54 with the search time and the road alone).

**In Auto a squad comes up on somebody who knows nothing of it** by the same laws of sight and fire, asked by `Section.Stalk`. It goes low and holds its
fire from where he could make out an upright man (`Look.Finds`) to the last look before he could make out one on his knee, sideways contrast
included. There it halts and all who have him in their sights fire together. It does so only if `Laws.Hits` from there is an eighth
better than from where it is, the same eighth as for a detour. Out of sight he counts as there while `Sighting.Located` says so.
A raised gun, a shot or pressure ends it at once, and it isn't tried again on the same order. No clock is involved.

**What an attack goes in for doesn't count.** An order to attack names its place, and the defenders within
`Skirmish.ContestRadius` of it cost nothing on the roads of that attack, the way to where it forms up included. Men sent along with armour weigh the road as the armour does.

What a metre in the open costs a whole rifle squad whose unit lives 830 s, in metres of quiet road. The weapon is where it was
reported and has it in sight (`1 + Laws.Hits × Laws.LostPerHit ÷ 6 × 830`, worked out on `d12d0a4fa2`). Where the armies'
own weapons differ the row gives the range over the four:

| Weapon, report of this second | 26 m | 50 m | 74 m | 98 m | 122 m | 150 m |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Rifle squad | 16 | 7.4 | 2.5 | 1.8 | 1.6 | 1.1 |
| Machine gun squad | 22 | 9.6 | 4.0 | 2.7 | 2.1 | 1.6 |
| Marksman team | 13 | 8.7 | 4.8 | 3.5 | 2.7 | 2.0 |
| Tank | 20–37 | 8.4–15 | 5.0–8.9 | 3.5–6.0 | 2.0–3.1 | 1.7–2.4 |
| Fighting vehicle | 70–100 | 34–50 | 18–26 | 11–16 | 7.2–10 | 5.1–7.0 |
| Attack helicopter | 80–89 | 45–49 | 26–28 | 16–17 | 11–12 | 7.7–8.3 |

No metre counts for more than 100. An army whose units are worth more for its income has a longer life, and the part above 1 grows in proportion to it.

**Checked** on `b9f195dec` against `332fc47dd`, the same starts for both, errors over the pairs of armies:

| | New minus old |
| --- | --- |
| Conquest, 240 games from both seats, won minus lost a game | Foundry +0.09 ± 0.06, Red Salt −0.03 ± 0.06 |
| Conquest, own dead minus the other side's | −3.9 ± 1.3 |
| Town Control, 240 games, points | Foundry +78 ± 36, Red Salt +108 ± 48 |
| Three armies, 96 pairs, decided within the hour | 48 → 55 % (+7 ± 6 points), dead a side −11.0 ± 3.5 |
| Four armies, 96 pairs, decided within the hour | 29 → 23 % (−6 ± 6 points), dead a side −2.3 ± 2.8 |
| Holdout, attackers' share of 320 | 39 → 42 % (+3 ± 3 points) |
| Breakthrough, attackers' share of 320 | 53 → 56 % (+3 ± 4 points): Foundry −8 ± 5, Red Salt +13 ± 5 |
| A game of 30,000 ticks | +0.29 ± 0.17 s, 0.010 ms a tick |

It doesn't make anybody walk toward a reported gun less often: 35.8 → 36.5 army-minutes in ten matches (+0.8 ± 4.4, 40 matches).

**Waiting for a closed road.** The computer's truck with a squad aboard waits out of sight while a gun covers every road.
Nobody knows how long the gun will stay. Who waits as long as the walk would take, and walks then, needs at worst twice the
time of somebody who knew it beforehand, and no fixed rule does better: the ski-rental rule (Karlin, Manasse, Rudolph and
Sleator 1988, [Competitive snoopy caching](https://doi.org/10.1007/BF01762111)). The walk is `Laws.MarchTime` from the
truck to the squad's quarter, counted from the last moment the truck was free to drive (`Commander.Drive`).

## Field lens

[FieldCamera](../Assets/Scripts/View/FieldCamera.cs) uses the same perspective projection through the descent into Follow. For vertical span S and angle A, [frustum geometry](https://docs.unity3d.com/6000.0/Documentation/Manual/FrustumSizeAtDistance.html) gives distance D = S / (2 tan(A/2)). At axial depth z the visible height is S × z / D. The supply survey has parallel rays.

The camera owner chooses the framing by eye. At 25–60 m the lens opens to 30° and looks down 33°. By 140 m those angles ease to 20° and 54°, then pitch reaches 71° at district scale. The aim rises by 5% of span for the approach, returning to centre at close and district zoom. Below 25 m substitute 25 × (3 + (S/25)⁴) / 4 for S in the distance calculation only. This keeps the eye above the street, with matching slope at the join.

`FocusFor` intersects the pointer ray with the held height. `Fit` intersects the top and bottom limits of the usable picture at each reported height, then tests its sides at each resulting depth. Individual bodies and track links follow their actual depth. Shared layers use the lower edge of the ground plane, whose projected half-height is S / (2 × (1 + tan(A/2) / tan P)). The shadow map encloses both corner rings of the frustum. The camera checks compare the image to the picked point and reverse the wheel across detail changes.

## Follow lens

`FieldCamera.Follow` uses a 35 mm lens on a 24 mm high gate. The vertical
angle is `2 atan(12/35)`. By [Unity’s frustum geometry](https://docs.unity3d.com/6000.0/Documentation/Manual/FrustumSizeAtDistance.html)
the distance to fit length L across two thirds of the picture is
`3 L / (4 aspect tan(angle/2))`. Use the vehicle envelope, the longer of
rotor diameter and airframe length, or two standing eye heights for a
person and space for a neighbour. Frame for a square through 16:9 and
let wider screens show more of the field. A near plane’s half diagonal
and depth give the clearance radius. Keep two near planes above head or
hull, level with the body in flight. These are shared framing choices.

The entry and return take 0.65 and 0.45 seconds. Motion follows an
exponential response with six time constants per entry (under 0.25%
remaining after a step). Facing changes take three times as long so a
soldier can turn his weapon without whipping the view around. After two
time constants behind another soldier, try a single step of one body
width sideways or up. The test uses the same height and shoulder width
as the shot and movement rules. The title
camp and Follow use the same projection and haze in `GroundShot`.
`ride=check` measures the same field before, during and after Follow.

In `FieldCamera.PoseEyes` the camera stays at the animated shooting eye.
Framing one metre across at half a metre gives `2 atan((1/2)/0.5) = 90°`
horizontally and `2 atan(1/aspect)` vertically (64° at 16:10).
The horizon stays level. The gaze follows the aim that starts the
soldier’s turn, a contact still known to the player, the direction of
travel at eye height or the watch sector, in that order. The rifle
stays in the hands. The eye can pick the new direction immediately.
The picture turns at head speed. For a fast 90° turn,
[Anastasopoulos et al., Fig. 3](https://pmc.ncbi.nlm.nih.gov/articles/PMC4369292/#Fig3)
show a mean peak near 285°/s after about 0.25 s. Their 448°/s is for the
eye. Use the smallest whole-body turn they measured as the ceiling even
on a larger turn. With constant acceleration `a = 285/0.25°/s²`, brake
at `v²/(2a)` degrees from the new direction. The same limit applies to a
reversal. These are camera choices based on the measured means.

The vestibulo-ocular reflex compensates for head rotation. The camera
adds the uncompensated fraction of each head step to its fixation.
[Walking and running pitch gain](https://pubmed.ncbi.nlm.nih.gov/8839825/)
of about 0.75 leaves 25%. [Crane and Demer](https://doi.org/10.1152/jn.1997.78.4.2129)
measured mean yaw gain of 0.77 while walking toward a distant target
with unaided vision, leaving 23%. They found remote image slip below
4°/s. We use that yaw fraction for running too and limit the combined
offset to `4°/s × frame seconds`. These are camera approximations.
The gaze and mouse drag together can turn away from the animated chest
by half the mean rotation (131°) and flexion plus extension (125°) in
[100 adults](https://pmc.ncbi.nlm.nih.gov/articles/PMC2899663/), split
evenly about centre for the camera. A remembered target behind him must
wait for his shoulders to turn. Release uses the same time constant
as Follow. Between the shoulder and the eye the lens lifts by one body
width over the pack and takes a quarter of the field entry time.
`ride=eyes` measures the change in direction per frame and
distance from the eye. It counts a turn when the demand exceeds the
largest change between two steps of opposite slip, `2 × 4°/s × dt`.
`wound` follows the hit back to his shoulder. `matched` records the original ten-second walk
and exchange of fire. With `reference` it runs the same orders overhead
and prints the same state and network fingerprints for comparison.

Terrain detail, windows and airborne dust use `FrameRadius` at each
surface's depth. A parallel lens keeps its original radius everywhere.
The overcast sky uses the CIE dome below. At night the lamp that lights
the landscape gives the moon's bearing and [half-degree diameter](https://science.nasa.gov/mission/hubble/multimedia/hubble-glossary/)
sets its size. Star positions are decorative.

## Film response

Both pipelines use the [scene profile](../Assets/Settings/SampleSceneProfile.asset) and a linear LDR grading table.
URP 17.7 applies the lens exposure, [AgX](https://github.com/sobotka/SB2383-Configuration-Generation), then the table
(`UberPost.shader` and `ApplyColorGrading` in `Common.hlsl`). The field and title share a master curve.
The drone uses its own grade and the thermal feed keeps its heat ramp. Bloom is calculated before exposure.

Use the installed Core 17.7 `ShaderLibrary/Color.hlsl` functions `NeutralTonemap` and `AgxAdjustableCurve`.
For a neutral grey of exposed linear intensity x, the old response is `N(x) = k H(k x)`, where `k = 1/H(5.3)` and
`H(t) = (0.2 t² + 0.0696 t + 0.00544)/(0.2 t² + 0.29 t + 0.0816) − 1/15`. Both AgX matrices have unit row sums.
At the AgX crossover p = 0.18, match the value m = N(p) = 0.18166863 and slope N′(p) = 0.91236588.
The toe `xᶜ/(xᶜ + pᶜ (1−m)/m)` has slope `c m (1−m)/p` there, so contrast c = 1.1046696.
URP's `Tonemapping.GetAgXCurveConstants` supplies the same slope to the shoulder, which reaches white at 16.29.

For each old [field master](../Assets/Scripts/View/VideoSettings.cs) input y, solve N(x) = y on the rising part
and move the key to AgX(x), keeping its output. The inputs 0.055, 0.18, 0.48, 0.76 become 0.0530773, 0.18,
0.4511221, 0.6735775. This preserves the four anchors at default daylight settings while leaving the top interval
for glints and flashes. The same correction follows every lighting preset, with no change to the lens or night gamma.

Checked analytically before the table, with neutral inputs 0.02, 0.04, 0.18, 0.6, 1.2, 8. Neutral gave
0.0213, 0.0426, 0.1817, 0.4703, 0.6886, 1.0000. AgX gave 0.0192, 0.0404, 0.1817, 0.4430, 0.6186, 0.9356.
For orange (16, 4, 0.4), the Rec.709 matrices and curve give (1, 0.873, 0.712) in place of (1, 0.998, 0.354).
These are mathematical samples. Graded colours, the transition to moonlight and thermal contrast need player captures.

## Picture from the aircraft

[`AirFeed`](../Assets/Scripts/View/AirFeed.cs) counts the share of the picture that still has to be sent. Ground that
stays in view is only moved and costs nothing. Zooming out by s keeps 1/s² of the picture, a shift of d keeps
1 − d/span, and entering, changing sensor or jumping to a distant contact keeps nothing. A strike in the picture
changes all of it, by the weight its flash already has. The link clears bitrate ÷ (pixels × bits per pixel)
pictures a second: 4 Mbit/s ÷ (1280 × 720 × 1) = 4.3, so a whole new picture is sharp after 0.23 s and an ordinary
pan never breaks up. Blocks measure 16, 8, 4 and 2 of the 720 lines while more than 3/4, 1/2, 1/4 and 0 is missing.
Pausing and reduced motion show the finished picture. Readouts and contact marks are on another layer and stay sharp.

**By eye:** the bitrate, the picture size and one bit per pixel for a new H.264 picture. No published figures for this
aircraft's stream were found. Clearing the picture evenly is a simplification of the encoder.

There is no camera tremble. [L3's MX-15](https://www.militarysystems-tech.com/sites/militarysystems/files/supplier_docs//PDS-MX-15-March-2018.pdf),
a comparable turret, holds its line of sight to typically under 5 µrad. Across its narrowest 1080p view of 0.43° that is
less than one pixel.

## Sun and sky

Red Salt lies at 31° N and fights on 21 March, Foundry at 50° N on 15 October (`Vale.Sun`). `Laws.SunAt` gives the way
to the sun from latitude, declination and hour. Noon stands at 59° and 31.6°. Foundry's sun rises at 6:41 and sets at 17:19, without the bending of its rays by the air.

- **Clear day:** the US Naval Observatory (Janiczek and DeYoung 1987, *Circular 171*, read in the
  [skylight package](https://github.com/bluegreen-labs/skylight/blob/main/src/subroutines.h)) gives `133.8 exp(−0.21 m)` klx on a face turned
  to the sun and `3.87 exp(−0.042 m) (1 + (h + 90°) sin h)` klx from the sky on level ground, the angle in radians. The air mass `m` is Kasten and
  Young's. Together they stay within 12 % of the *Explanatory Supplement*'s table from −3° to noon. **Haze** transfers
  part of the beam into the sky without changing total light. `Veil` preserves the accepted noon shade by eye. Until 25 December
  the sky followed the Illuminating Engineering Society's `0.8 + 15.5 √sin h`
  ([Srikonda 2017, table 1](https://www.ijltet.org/journal/151736898125%202081.pdf)). That curve starts infinitely steep, so the light fell in one
  step at sunset, and at 2° level ground got twice the table's light.
- **Dusk:** `log E = 2.88 + 21.81 x − 258.11 x² − 858.36 x³` with x = h/90, *Explanatory Supplement to the Astronomical
  Almanac*, table 9.34.1. The scan reads 658 or 858. Only 858 meets the next row at −5° (10.4 lx) and gives the 3.4 lx known for
  the end of civil twilight. The day ends at 786 lx, the table has 759 there. Dusk starts where the day ends, and
  both curves are about equally steep there (0.65 and 0.56 of the light for each degree).
- **Colour:** each colour keeps `exp(−τ m)`. Rayleigh scattering plus haze (Ångström exponent 1.3) gives
  `SunColour` at 610, 550 and 465 nm. Its green channel and `Daylight` share `GreenDepth`.
- **Shade:** sun and sky are drawn in the proportion of the clear day above, 5.4 : 1 on level ground at Red Salt's noon and 4 : 1 at Foundry's.
  A measured check: at Dhahran 0.11 of a clear March day's energy came from the sky ([abstract](https://www.osti.gov/scitech/biblio/5685099)). With
  130 lm/W for a clear sky and 70 to 105 for the sun ([review](https://scilit.com/publications/229adcadcff539a78e6b71e9bcb14818)) that is
  4.3 to 6.5 : 1 in light. A shadow lets no sun through. **Reflected light.** Open ground returns a share in its own colour by Lambert's
  law to every side: what the land's own ground image gives back, 0.42 in Fallujah and 0.38 at Red Salt, and `Laws.GivenBack` (0.26) at Foundry, whose image is mostly meadow while its walls stand on
  paving (`Land.GivenBack`, `Land.Earth`). Until 27 December all three gave back 0.26 of nearly grey, and Fallujah's walls got 0.68 of this light in the shade at noon. An upright face sees half sky, half ground. The ground at the foot of a shaded wall of height H lies in shadow for `H cot h`. From half
  its height, ground beyond that, lit by the sun or the moon, fills `sin h / √(4 − 3 sin² h)` of what the wall sees below the horizon: the view factor of a strip,
  0.65 at 59°, 0.29 at 32°, 0.10 at 11°. A face turned down gets twice that half. Level ground gets nothing from walls: a sunlit wall is about
  as bright as the sky it hides, and close to it less sky lights the ground: `Enclosed` in `ReflectedSky.hlsl` takes that share from the depth picture within 0.8 to 4.5 m, by [Jiménez et al. 2016](https://www.iryoku.com/downloads/Practical-Realtime-Strategies-for-Accurate-Indirect-Occlusion.pdf), at its true strength. Half the sky gone is half the skylight gone; sunlight, lamps and haze keep all of theirs. Until 25 December it was raised to the power 3.2 and laid over the finished picture, sun and haze included. **By eye:** men
  are darkened to the power 3.5, or a man would stand out by 1.0 stops instead of the 1.35 he had (six men at 22 m, five in the shade; 1.31 at 3.2). Until 25 December noon was set by eye at 3.2 : 1 and
  shadows let up to 18 % of the sun through, so shade kept 38 % of the light at Red Salt's noon. Now it keeps 16 %.
  **Vehicles in the shade.** Paint gives back 5 to 12 % of the light it gets, dark green the least, and its rough skin mirrors 2 to 3 % more: the whole sky and the ground that lie its way, as bright as they are,
  by the fit of [Karis 2014](https://www.unrealengine.com/en-US/blog/physically-based-shading-on-mobile) (`Mirrors` in `ReflectedSky.hlsl`), less what is hidden within 4.5 m. In the sun that hardly shows; under the sky alone it is a third of what the eye gets from a dark hull.
  Until 27 December a hull mirrored 28 % of a grey sky, and its folds were darkened to the power 3.5 like a man's. A T-90M behind a tower at Foundry was drawn at 0.016 of a screen's white, its darkest tenth at 0.005, on paving at
  0.033; with the sky in it 0.026 and 0.012. The camera had no part in it: from deep shade to sunlit road the picture keeps 0.87 to 0.94 of the difference. At eye level under cloud the upright side of an IFV went from 0.35 to 0.52 of the road beside it; the front of a Stryker
  [under a grey sky](https://www.flickr.com/photos/37585279@N03/3835795589) has 0.49 of its asphalt. Under the moon a tank is 1.06 times as bright as it was. **By eye:** how bright sunlit ground is
  drawn at the reference noon (`Sunlit`). At night `MoonSpread` and `MoonThrough` keep men readable in shadow. In the light alone a man in moon shade stood out more (1.5 stops against the ground, root mean square over his outline, at 22 m) than on
  sunlit grass at noon (1.3). But a screen in a lit room gives back about 1 % of its white, and with that he had 0.8 against 1.2. Until
  26 December shadows let 14 % through and moonlit ground lit no walls. That brought him to 1.0,
  and close to a dark wall at 02:22 his outline was lost all the same. The adaptation below now takes care of him. Glass, smoke and haze take the light of an upright face.
- **Adaptation:** the picture keeps the p-th power of the light the lens adapts to (`Laws.Lens`), a straight line in log light. p follows from
  one demand: the darkest open ground, in the shade of a house, is drawn as bright under the moon as that of the darkest land at the accepted noon. Then a man on it
  stands out as well at both, whatever the screen and the room give back. With σ the share of the light on level ground that is left
  in the shade and A the light the land's ground gives back, `p = ln(σ_night ÷ σ_noon × A ÷ A_dark) ÷ ln(E_noon ÷ E_night)` (`Laws.Kept`). σ is 0.157 at 59° (the sky) and 0.526 under the moon (its sky, the tenth from everywhere
  and 35 % of the rest), E is 101,700 and 0.133 lx. A is the median luminance of the land's own ground image: 0.173 at Foundry, the darkest, 0.421 at Fallujah and 0.376 at Red Salt
  (`Land.GroundShare`). So p = 0.089 at Foundry and 0.147 at Red Salt. No screen, room or eye is in it. Until 26 December Red Salt had Foundry's power, and its
  sand under the moon looked like an overcast day. Now it is 2.2 times as dark there, 1.3 times at sunset, and the same at noon. In numbers, on ground in moon shade with
  1 % of white given back, a man half as bright as the ground stands out by 0.80 stops at Red Salt (0.90 before) and by 0.84 at Foundry. Seen in the game on 26 December: a squad on open sand at Red Salt reads at 22 and 55 m. Until 26 December p was 0.13, set by eye. Against that
  Foundry's night is 1.73 times as bright, sunset 1.2, the sun at 11° 1.08, noon the same (Foundry's 3 % lighter), and it still only ever gets darker from noon to midnight.
  Checked on two pictures of the same place at 22 m (five men, root mean square over the outline, 1 % of white given back): 1.23 stops at noon,
  1.02 at 02:22 with the old power. The night picture made 1.7 times as bright gives 1.17. Lamplight on the ground and closed cloud use the same power. Fires have their own rule (`Laws.FireLens`). The light the lens adapts to is measured by the
  way the camera looks. **From above** it is the light on level ground (`Laws.FromAbove`): walls only take the sunlight that the
  ground in their shade lacks, so however long the shadows are, the whole picture gets what level ground would. **At eye height**
  (the title camp) half of it is faces turned to the sun (`Laws.Glare`). Such a face sees the
  bright sky around the sun: integrating the CIE's standard clear sky (type 12 of [ISO 15469](https://standards.iteh.ai/catalog/standards/iso/30c18c4b-2577-444c-a14a-18b25717cdb1/iso-15469-2004))
  gives it 1.13 times the skylight of level ground at 59°, 1.44 at 32° and 1.5 to 1.64 below 20°. `1.6 − 0.65 sin² h` stays within
  6 %. The lens is set for each land's own noon. Set by eye: the factor 1.2 in `FromAbove`, which splits the change at noon between the
  two lands: Red Salt 9 % darker, Foundry 15 % lighter. Until 25 December the field used `Glare` too. Then a low sun closed the lens for
  walls it hardly shows from above, and golden hour came out darker than sunset. With the sun at 11° the picture is now 1.7 times as light.
  Eq. 4.11 of [Krawczyk 2007](https://people.mpi-inf.mpg.de/alumni/d4/2014/krawczyk/phd/krawczyk07phd_final.pdf),
  `key = 1.03 − 2 / (2 + log₁₀(L + 1))`, first published by Krawczyk, Myszkowski and Seidel in 2005, was tried for the same job. With 80 cd/m² per
  1000 lx it makes noon 20 times as bright as night. A night that stays readable allows about 3, and squeezed to 6 it already told dusk from night less
  well than a straight line (1.3 against 1.4 times).
- **Glow in the west:** a face turned to a low sun gets 1.6 times the skylight of level ground, an even sky gives 0.5. The remaining 1.1 come as
  a wide light from 8° above the horizon on the sun's side, from 6° of sun height down through dusk. Height, softness and colour (the sun's at 6°) are set by eye.
- **Moon:** sunlight through the same air. `Laws.Moonlight` is `Laws.Daylight` at the moon's height, scaled so that the full moon overhead gives
  0.269 lx on level ground. So moonlight and its shadow stand in the same proportion as sunlight at that height, 4.3 : 1 at 35°. It adds to the dusk.
  By eye it stands 35° high all night, so that no place gets brighter again after dusk. It gives the light of a full moon, and a full moon is
  [opposite the sun](https://aa.usno.navy.mil/faq/moon_phases): in the east at six in the evening, south at midnight, west at six in the morning.
  Everything that asks how light the night is takes the 0.133 lx it gives at that height (`Laws.Moonlit`). Until 26 December it went
  round with the sun, west in the evening and north at midnight, and lamps, night colours and fires reckoned with the 0.269 lx of a moon overhead. The disc is drawn where
  the moon stands, from sunset on. Until then it stood where the main light came from, so it hung in the glow of dusk and jumped.
- **Sun and moon change places** 8.7° below the horizon, where glow and moonlight are equal and no shadow is left. What asks only where the light comes from, not
  how strong it is, goes with `|sun − moon| ÷ (sun + moon)` (`_FieldLead`): the relief on the wide map, the lit side of crowns and clouds, and the haze towards the light.
- **How far the shadow map reaches over the field:** from the standard setting up, to the farthest ground in the picture and no
  further: the far corner on the lowest ground, `depth × √(1 + tan²wide + tan²high)`, divided by the 0.89 of the reach at which the
  pipeline begins the fade, rounded up in steps of 2^⅛ and never past 1.25 × the depth or the setting, whichever is more. On level
  ground in a 16:10 picture it falls from 235 m to 54 m at a 10 m view and to 181 m at the opening view, and one of the map's 4096
  texels from 6.1 to 1.4 cm and from 7.2 to 5.5 cm. Worked out from the camera's numbers, not yet seen on a film.
- **Shadows of far trees:** a crown h metres up throws its shadow h cot(height of the sun) away. The shadow map reaches the far edge of the picture
  from any height (`VideoSettings.ShadowReach`). On the lower settings, which end it sooner, and at eye height the ground past it looks for crowns up-sun
  in the picture of all trees, between 1.8 and 7.1 m up: at two heights with a high sun, four under the moon, thirteen below 15°, so that a long shadow stays in one piece.
  The longest is that of the glow of dusk, 8° high. Until 26 December they stopped growing at 38°: at 11° they were 11 m long instead of 36.
- **How much of a city house is drawn:** as much as shows on the screen, by the metres one pixel spans there (`CityPicture`), whatever
  lens looks. The eye tells two lines apart that are two pixels from each other, so what is narrower than a pixel only flickers:
  bars and frames of 5 cm go once a pixel spans that much. Of what else hangs on a house, what is under 1.7 pixels wide or 16 in all where that level
  begins goes too (`HouseMesh.Small`), so nothing larger is ever seen to vanish. A window sits 11.4 cm deep in its wall (`HouseMesh.Fit`). Once a pixel spans that much, a wall is one
  piece with its panes laid on it, and `City.shader` works out where the look into each opening ends: from the height e of the look over the wall's own, the
  sill hides what lies lower than depth × e ÷ (look towards the wall) (`back`). That halves the triangles from 200 m up, most of them were smaller than 8 pixels. Pieces
  join only along a whole shared side (6 cm), so no set-back corner is squared off: on 183 houses seen from three sides the shape differs from the nearer level by 0.16 m² a house. From 0.4 m, where a window is three pixels wide, a wall is one face as bright
  as its bricks and its panes are together. Panes count with a quarter of the light of the wall, **by eye**.
- **Red Salt and Foundry houses.** Each closed, untouched house uses the same 5, 11.4 and 40 cm steps as the city, at the nearest
  point of its bounds. The near mesh stays in charge of sight, support and damage. `Art/far_houses.py` keeps the original dye
  swatch and corner normals, following cloth to half a pixel per grid axis. At 11.4 cm it projects shallow relief onto four
  elevations. At 40 cm it also folds away the narrow returns on top. Outward panes keep their UVs and their household’s lamp.
  The dark liner sits one wall thickness (22 cm) inside the shell. The 12 directions and three slopes for occlusion, 128 texels
  per elevation and the 50 cm exception for roof rails are sampling choices. Across all three merchant roofs the street goes
  from 58,898 exterior triangles to 12,496, 6,437 and 2,350 in Blender. Combined player timing and zoom review remain with QA.
- **Shadows of a town:** the shadow map covers the ball round what the lens sees as far as shadows reach, so one of its texels is
  `√(high² + wide² + reach²) / side` wide, 0.40 m with 700 m in view on the finest map. From 0.2 m (`TownShadows.Shift`), 350 m in view,
  an untouched house casts the shadow of a stack of boxes: seen from above, each cell of 0.25 m is as high as the highest thing over its
  middle, rounded down to 0.25 m. Measured on eight houses with all their roofs, the sun at 15° and 40° from two sides: the edge of
  the shadow lies 0.02 to 0.18 m inside the true one in some places and 0.03 to 0.22 m outside in others, on average along it, for 420 to 1,400
  triangles instead of 3,100 to 16,900. Open porches count as solid. So that level roofs do not shade themselves the boxes move along the light as far as the
  pipeline would sink a level face: `½ × 2.5 texels × (1 − sin h) / sin h`. That leaves a shadow on the ground where it was.
- **Shadows stand still while the sun moves:** the sun of a twelve-minute day turns 0.0125° in a thirtieth of a second. The shadow map counts its texels from the corner of the land, so
  half a kilometre from there they slid by two a picture, and every shadow was cut anew. `VideoSettings.Steady` turns the light by less than half a texel at that distance, so that the texels lie
  where they did at the place the lens looks at: at most texel ÷ 40 m = 0.08°, a seventh of the sun's own width. Beside it they still
  turn with the sun, up to 0.04 texels a picture 12 m off and 0.17 at the rim of a picture 60 m high. While the view zooms the map grows in steps of 2^⅛ (`Stepped`).
- **Straight shadow edges under a low sun** (`VideoSettings.Aslant`): on level ground a texel of the shadow map is 1/sin(height of the sun) times as long as wide, 33 cm for 6.5 cm at 11.5°.
  A roof edge lies level in the sun's view, so on a level map it runs along the rows, and each step from one to the next is a tooth of that length, up to several metres from the next.
  The map now lies 20° aslant about the ray. Worked out with the pipeline's own filter (5 × 5 tent) for eleven directions of the edge, sun at 11.5°: the edge strays 12 cm instead of 25,
  at worst 14 instead of 32, in steps closer than the soft edge is wide. Exactly 45° would be worse again (23 cm), as the steps then follow the diagonal. Over a day the
  slant grows by itself with the way of the sun, by ∫ sin h dA: 17° on Rimewater, 55° on Foundry, 113° and 118° in the desert. From 20° it stays 15° or more off level and upright
  while the sun is under 25°. Level ground shades itself by .02 % at most under that sun, .1 % at noon. No more texels, no softer edge, no cost.
- **Sun flecks under a tree:** a gap between leaves draws nothing finer than the sun's disc, 0.53° or .0093 of the light's way to the ground: 10 cm from a crown 8 m up with the sun at 45°.
  Nor can the map draw anything finer than two of its cells (Nyquist). Leaves cast their shade blurred by the wider of the two (`SceneryShadowFragment` in `Grove.shader`), and where they
  cover less than .6 of their place the sun comes through, which lets a fifth of it pass a single spray. The holes used to stand in the air in blocks of 4 cm; swaying leaves slid through them and
  single spots under the crown lit up and went out within three pictures. A model with cells of 5 cm and the same light gives a third less flicker, measured against the shade's contrast.
- **Low sun on rough ground:** a face catches the sine of the sun's height, but clods, ripples and blades lean every way. For slopes
  scattered by s, level ground catches `a Φ(a/b) + b φ(a/b)` with a = sin h and b = s cos h (`Sunlit` in `ReflectedSky.hlsl`), the mean
  of the lit part of a normal distribution. Φ(z) is taken as ½ + ½ tanh(0.7988 z + 0.0353 z³), after
  [Page 1977](https://scilit.net/publications/4bd8236f99090939e272c4490201f14b) (in the form others quote), off by 0.00014 at most.
  At 5° and s = 0.35 that is 0.19 instead of 0.09. At noon nothing changes. This is a choice
  for the picture, not a balance of light: sides turned to a low sun also shade what lies behind them
  ([Smith 1967](https://doi.org/10.1109/TAP.1967.1138991)), and with that shade every square metre is back at the sine.
  Measured on the ground scans (root mean square of the slope along one axis): sand and crust 0.13 to 0.20, their pebbles 0.25, both together
  0.32, tarmac 0.10, ploughed soil 0.48, grass 0.24. The scan has flattened standing grass, so it takes 0.4 by eye.
- **Grain of the ground:** every ground scan lies at the size it was photographed: sand 15 m to a tile, pebbles 4 m, tarmac seen from
  above 30 m, turf 3 m, tilled soil 2 m (ploughed 4.6 m by eye). Bare rock is drawn at two thirds. Tarmac and concrete show the 8 to 16 mm stone
  chips of [Asphalt 04](https://polyhaven.com/a/asphalt_04), 4 m to a tile and 2 mm to a texel, with the contrast of the photograph. Until
  25 December they took their grain from the pebbles, 2 to 10 cm wide between cracks of dried mud.
- **Worn paving:** [Pomerantz et al.](https://heatisland.lbl.gov/publications/examples-cooler-reflective-streets) measured concrete albedos from .18 to .35.
  [ACPA, table 1](https://overlays.acpa.org/Downloads/RT/RT3.05.pdf) gives .10 to .15 for aged asphalt. `Weathered` in `AmberGround.shader` takes the survey's cement
  towards neutral .18 where dirt settles. `StreetSurface` uses the asphalt range on roads. These are solar measurements used as visible reflectance estimates.
  By eye, runoff collects in joints and the low points of the scanned surface. On Red Salt the exposed stone takes road sand in proportion to the depth below the top of the relief map.
  Ruins use the black ash reflectance above, .04, near the actual break, with dust on the upper faces. None changes cover.
- **Road shine:** open tarmac and concrete mirror the sky (`Mirrors`) and the sun (`Glare`, both in `ReflectedSky.hlsl`): GGX slopes, Smith's shade, Schlick's
  share with the 4 % `LandLight` already assumes. The width of the slopes comes from the CIE road classes (CIE 66-1984, [as the FHWA prints them](https://international.fhwa.dot.gov/euroroadlighting/04.cfm)). Their specular factor S1,
  a road's luminance under a lamp 63° from upright ahead of the eye against one straight above, both seen 1° above the road, is 1.11 for asphalt of dark stone (R3) and 0.25
  for cement concrete (R1). With the albedos above, .12 and .25, that takes α = .53 and .84 (perceptual .73 and .92 in `AmberGround.shader`). What the surface mirrors comes out of
  what it scatters, as the measured albedos count both, so from 60° and steeper a road changes by less than a sixth. Toward a sun 8° high and seen at 8° asphalt gives back
  16 times what it did. Sand, snow, dug earth and soil don't shine. The slopes widen by the normal's turn within a pixel (Tokuyoshi and Kaplanyan 2019), so no pixel sparkles.
- **Streets between houses:** two lanes of 3 m and a pavement of 1.5 m on either side ([SNiP 2.07.01-89, table 8](https://zakonbase.ru/content/part/384693)).
- **How steep a street on Foundry may be:** 6 % on a street of a works district, 8 % on a lane under 6 m wide beside it (same table 8, rows for works and warehouse districts and for side lanes). `ground.graded` lays each bed in the middle between the lowest and the highest line that keeps to that and touches the old ground; base yards keep their level. The ground beside follows the beds around it, each weighted by 1 ÷ (6² + distance²)², after [Shepard 1968](https://doi.org/10.1145/800186.810616), up to 60 m away. The bake stops when a street is over by 2.5 points along 15 m of it.
- **Race to the square:** each army's loaded first lorry may come from one yard later than from the other by less than a squad needs on foot across an edge block, √(area ÷ 4) ÷ its pace. `RoadChecks.OpeningRace` drives it. **By eye:** that one block is the measure.
  What is left up to the houses is front yard. Fronts stand at least 15 m apart ([2.12](https://dnaop.com/html/54080_2.html), for houses of two and three storeys).
  19 streets of Foundry are built so; one lane by the machine shop has room for 5.4 m only. Side by side the houses keep what their lots allow, 5 to 6 m in the middle.
- **Kerbs:** a kerb shows 12.5 cm above the gutter ([Nottinghamshire's standard detail](https://www.nottinghamshire.gov.uk/media/3764375/sd_11_01-construction-details.pdf)) and
  6 mm where people cross ([Milton Keynes](https://www.milton-keynes.gov.uk/sites/default/files/2026-05/MKCC-1100-004%20-%20Concrete%20Kerbs%20and%20Channels%201%20of%202.pdf)). The ground itself stays
  flat: `Kerb` in `AmberGround.shader` follows the line of sight to the raised edge, and the sun's to its shadow. Men and wheels do not feel it.
  Kerb stones are 91.5 cm long, flags 57 cm. Rows follow the kerb. The joints across them come from three grids over the map,
  60° apart, so a stone is 1 to 1.15 times as long, and the pattern holds round corners and where streets meet (`Stone`).
- **Wet bank of a river:** water climbs C ÷ (e × D10) in soil ([Peck, as given here](https://www.e3s-conferences.org/articles/e3sconf/pdf/2020/55/e3sconf_e-unsat2020_03017.pdf)): 50 cm in fine sand of
  0.1 mm, with C = 30 mm² and e = 0.6. Up to 15 cm it is soaked, and from there it dries out. Wet ground of dry reflectance d gives back 1 − 0.98 (1 − d) ÷ (1 − 0.475 d), because the skin of water throws part of the light back into it
  ([Lekner and Dorf 1988](https://doi.org/10.1364/AO.27.001278), equation 1), so 0.30 becomes 0.20. The skin mirrors the sky as water does, 2 % from straight above. Up to about 1.7 m above the water the bank is the silt that floods leave, without rock or pebbles. **By eye:** the silt's grey brown (0.29, 0.25, 0.17), its pale crust of salt (0.42, 0.38, 0.29) and the algae by the water (0.19, 0.19, 0.10), where they lie and how high the silt reaches, that the damp thins out up to 80 cm because silt lifts water further than fine sand, the 15 cm, how rough the skin is, and how far the edge wanders (16 cm up or down).
- **Dust on the streets of a dry city:** it stays where no wheels pass. `traffic` in `Art/ground.py` drives a day's cars over the real street network: on the right, one lane per 3.5 m, straight on through a junction or on an arc from lane to lane,
  shared out by how busy the ways out are. Two wheels 1.5 m apart with a 20 cm tread pass each spot as often as cars wander beside their line (a normal spread). Where n wheels pass in an hour, n ÷ (n + 10) of the dust is gone (`FallujahTraffic.png`, 50 cm a pixel, `Swept`).
  The rest lies thin between the wheels. The wind lays sand along the kerb, .4 to 3.6 m wide. Towards the street it thins out: where n grains lie on each spot, laid at random, 1 − e^−n of the tar is covered. It stays in cracks and in the pores of the tar before it covers the stones (`StreetDust`).
  Of the photographs of tar only what is finer than 1.2 m counts as wear, their wide clouds and bands were light. One place in two of 9 × 9 m was dug up and closed again, seven in ten of 48 × 48 m have a pipe trench of .64 m across the street (`Mended`). **By eye** after photographs of streets in Fallujah: those measures of sand, patches and trenches, the cars an hour of each kind of street (`CARS` in `Art/fallujah.py`, 3 to 500 each way),
  that they wander 50 cm and up to 70 cm in a bend, that the wind of a passing car counts for 0.08 of a wheel (1.4 m to either side, a normal spread), the 10, the colour of the dust (0.50, 0.40, 0.27) and that sand buries nine tenths of a side street's pavement.
  Past the edge of the battlefield no car is driven. There a street is as clean as its kind is on average inside, measured from the same picture: 0.71 of the dust gone in the middle of a main road, 0.30 in a side street, 0.6 less of either at the kerb and even from 2 m in. The far picture's tone tells the kind (`Quiet`).
- **Street wires:** four bare aluminium wires of 50 mm² between the poles, [9.3 mm across, 145 g/m, breaking at 8.28 kN](https://www.scribd.com/doc/249008636/Overhead-Line-Conductor) ("Ant", BS 215). A wire hangs w L² ÷ 8 T below the
  straight line between its ends: 17 cm over 35 m at 1.3 kN, 62 cm at 350 N. The picture gives a wire the share of the pixel it really covers, a fifth from the height of play, and lights it as a matt cylinder,
  ((π − φ) cos φ + sin φ) ÷ 4 (`Wire.shader`, `StreetWires`). **By eye:** how far old wires have crept within these limits, and the cable to each house (12 mm, 150 g/m, 70 to 260 N).
- **Date groves:** [287 palms to the hectare](https://revues.cirad.fr/index.php/fruits/article/download/33486/36640/40275), the mean of Iraq (Laville 1966), so 5.9 m from trunk to trunk (`groves` in `city_streets.py`).
  In `autumn.palm`, each pair of leaf faces has the same UVs and lighting normal, so `GroveSheet` draws one surface from either side in all passes.
  The distant stalk tapers from twice the old strip width (62 mm) to zero, keeping its area (base × length ÷ 2).
  The five-sided distant trunk keeps the root, flare and bends. Its largest radial error at the flare is 0.175 × 1.56 × (1 − cos 36°) = 52 mm, below one pixel as the crown enters at 110 m half-height on a 1080-line view.
- **Paving on a slope:** ends between 31 and 39 cm of climb a metre. The steepest street there is climbs [34.8](https://guinnessworldrecords.com/world-records/62907-steepest-street-road).
- **Foundry pasture:** [Natural England TIN088, p. 6](https://www.lincstrust.org.uk/sites/default/files/2018-03/illustrated_guide_to_managing_neutral_pasture_for_wildlife.pdf#page=6) describes clumps on 20–30% of grazed pasture. `foundry.tussocks` takes the upper quarter of the field texture and leaves longer margins by fences, trees and hollows.
  [Worcestershire’s grassland guide](https://doczz.net/doc/1964785/grasslands---a-landowner-s-guide) gives 30–40 cm before the hay cut. The unmown autumn patches use 25–45 cm around that midpoint by eye. This is a mesh height, not additional cover.
  [Five planting places per m²](https://meadowmania.co.uk/collections/wild-flower-meadow-wild-flower-plug-plants) is a spacing proxy. Wild grass has six central sprays and shorter side shoots. Half the samples at √(3/5) m pitch give each patch 6/5 m² on average. `Landscape.Grow` scales the fan to that disc at 35 cm. `Grove` takes its root colour from the ground survey.
  Dry tips, thistle mix, occasional 10 cm fieldstone and six-metre rut fade are by eye.
- **Grass on a bank:** earth laid out round a house, up to 28 m from its middle, or moved by half a metre and more to grade a street, bears grass up to 1 in 1.5 (34°, `meadow` in `Art/foundry.py`).
  [A US highway survey](https://webarchive.library.unt.edu/web/20130214122248/http:/www.cflhd.gov/contracting/construction/documents/TarryallRevisedGeotechMemo.pdf)
  of sandy cuttings asks for that slope so that they grow over, and found none at 1 in 1 that had. In the open country rock shows from 1 in 4.5, set by eye.
  `AmberGround.shader` draws ledges only where this survey has bare rock, on both maps. The reach of 28 m is by eye too.
- **Leaves in the desert:** a clean creosote leaf returns about 0.18, 0.24 and 0.13 of red, green and blue light, a dusty one 0.33, 0.31 and 0.24
  ([Sharifi et al. 1997, figure 8](https://www.resolutionmineeis.us/sites/default/files/references/sharifi-gibson-rundel-1997.pdf), read off the curve). The leaves here have the colour halfway between. Their brightness, 0.15, is by eye:
  one card stands for many leaves that shade each other. All seven kinds have it, whatever colour their autumn picture has.
  In Foundry `CrownLight` in `Grove.shader` keeps the atlas colours and applies the wide tree law above, exp(−.55 n). By eye, n goes from one overlapping spray in the middle to zero at the rim.
  When a tree covers a unit, `Landscape` opens the same pixels through every layer of the tree over a quarter second. By eye, 24% remains visible. The shadow stays whole.
- **Lamps:** a lamp of I candela h metres above level ground lights a place r metres from its foot with `E = I h / (r² + h²)^1.5`
  if it shines alike to every side, as a bare bulb does, and with `E = I h² / (r² + h²)²` if it is a lantern with a flat glass, which by
  Lambert's cosine law gives less to the side (`Laws.LampLight`; `LampLight` in `ReflectedSky.hlsl` draws both). Light of several lamps adds up, up to four at one place.
- **Windows:** the lamp in a lit ground-floor room stands behind the window's own opening, measured on the drawn glass
  (`FieldView.Glazed`), and lights a place only if the straight line between them passes that opening beside its upright and
  its rail. So the patch has the window's shape, stretched. The lamp is a bare bulb of 100 W with about 1340 lm (from memory), 107 cd to every side, 2.4 m
  up, 1.5 m behind the pane, which lets 80 % through: at most 5 lx. **By eye** a globe 30 cm wide hangs round the bulb, so edges blur
  with distance: 45 cm where the ground is 1.5 times as far from the pane as the lamp. The lit room shines out as well, 24 cd/m² over the whole pane
  by the cosine law, to every side: that is the soft light round the patch. By eye the light
  is gone 5 m outside, curtained windows and those upstairs throw none.
  Houses are drawn at true size, so these are drawn metres.
- **Seen against the ground:** ground under E lux of lamplight and G of day and moon looks `(1 + E/G)^⅓` times as bright
  ([Stevens](https://en.wikipedia.org/wiki/Stevens%27s_power_law), 0.33 for a wide target in the dark), and its colour is the two lights
  mixed by lux. So under a street lamp the moon's blue and the moon's shadows are gone, and a surface is as bright as it faces the lamp. 2 lx add 1 % at 50 lx,
  12 % at 5 lx and make the ground under this moon 2.5 times as bright. How bright lamplight is drawn has one number set by eye, 1.6 in `Laws.Lamplit`.
  With it, ground that gives back 0.26 is drawn at 0.55 under 12 lx at Foundry's night, as in the noon sun there (0.56), and at 0.25 at Red Salt, whose noon has 0.64. Street lamps give it 7.5 lx and windows at most 5, 0.47 and 0.41.
  Counting a lux from a lamp like one from the sky would remove that number but give 1.42 and 0.82: pools brighter than the same ground in full sun, at Foundry plain white (worked out on 26 December, not filmed).
  The panes themselves show 24 cd/m² (a room at 150 lx, inside the 108 to 215 lx that guides
  [quote for living rooms](https://www.superbrightleds.com/blog/residential-recommended-lighting-levels.html), whose walls give back half) and follow `Laws.Lens` up to the brightness set by eye for the
  night, which they reach at 33 lx.
- **One colour** (`LampColour` in `ReflectedSky.hlsl`) for the pane, the light it throws and the lamp's head: a black body at 2700 K,
  adapted as [CIECAM02](https://en.wikipedia.org/wiki/CIECAM02) does it for an eye that has taken up part of the lamp's colour. In the dark that part is 0.66 where the lamp is the
  only light. **By eye:** half of it, 0.33, as the lamps share the view with the moon.
- **Base tents** have two lamps of 35 cd (by eye) on 2.3 m posts beside the door, 6 lx below each.
- **Street lamps** have their head 7.3 m up. 400 cd give 7.5 lx below it, the mean of
  class P3 for streets in EN 13201-2, and more than a full moon out to 15 m. By eye only those within 30 m of a flag burn. One
  goes out for good when its post is cleared away.
- **Who has light** follows from the hour and from where house and window stand (`RoomLight` in `Glazing.shader`, `FieldView.Windows`).
  `Laws.Awake` is the share of homes with somebody in and awake, by the hour, for families of three or four in the UK Time Use Survey:
  89 % at 19:00, 93 % at 21:00, 62 % at 23:00, 10 % at 1:00, read from figure 2 of
  [Flett and Kelly 2016](https://strathprints.strath.ac.uk/56307/1/Flett_Kelly_EB_2016_An_occupant_differentiated_higher_order_Markov_Chain_method.pdf).
  Every house has its own bedtime from it. By eye an awake house lights one of the four rooms on each floor, two of five windows of
  a tower's flats are lit at most, and half of them have drawn curtains. They are switched on one by one between 800 and 33 lx.
  Within 40 m of a shot the player sees flying or landing, or of a shell they see burst, the houses go dark for two minutes or a little longer, both by eye (`FieldView.Hush`).
  A window a soldier has opened is dark.
- **Light held by the player** (Settings) is an hour of the same day (`VideoSettings.UpdateLighting`). Afternoon is 14:30. Golden hour is the
  sun 11° high, which is 17:09 on Red Salt and 16:06 on Foundry (`Laws.HourAt`), because Foundry's sun is down by 17:19 (`Laws.SunAt` leaves out how the air bends its light, which would be five minutes more). Shadows are
  five times as long as a thing is high, so a street has strips of sun and of shade.
  Over the title camp the sun stands at 21.7°, early or late.
- **Passing clouds** (`Landscape.CloudCover`): the clouds that cover most of a sky of fair-weather cumulus are 400 to 1,250 m wide, 700 m in the
  trade-wind case ([Neggers et al. 2003, table 2](https://cdn.knmi.nl/system/data_center_publications/files/000/066/549/original/neggers_03_jas.pdf)).
  The pattern repeats every 1,200 m, which makes the widest shadows, weighed by area, 700 m. Until 26 December it repeated every 174 m,
  with clouds of 100 m. The bright patches with a soft edge that remain are ground somebody sees (`GroundShade`), not sun. How dark they are, 36 % at most, and how fast they pass, the ground wind, are **set by eye**.
- **Overcast** (`VideoSettings.Cloud`): the afternoon's sun behind closed cloud. Kasten and Czeplak 1980 give global light as
  `1 − 0.75 (N/8)^3.4` of the clear day, so a quarter at N = 8 (*Solar Energy* 24, 177-189, quoted from memory, the exponent plays no part
  here). The CIE's overcast sky `(1 + 2 sin γ)/3`
  ([colour-science](https://colour.readthedocs.io/en/latest/generated/colour.phenomena.sky_luminance_distribution_overcast_CIE2003.html))
  integrated over half a sky gives a wall 0.396 of the light on level ground. An even sky gives 0.5, so `1 − 2 × 0.396` = 21 % of the
  light comes from above and casts the only shadow. Its colour is that of sun and sky together. Overcast is usually bluer than clear daylight
  ([Lee and Hernández-Andrés 2005](https://www.researchgate.net/publication/7564666_Colors_of_the_daytime_overcast_sky)). We take 6504 K
  (D65) against the 5700 K typical of Granada
  ([Hernández-Andrés et al. 2001](https://www.researchgate.net/publication/11945067_Color_and_spectral_analysis_of_daylight_in_southern_Europe)). The pair is a choice.
- **Clock:** Red Salt starts at 7:00 with the sun at 13°, Foundry at 8:00 with the sun at 12° (`Land.Morning`).
- **The light's colour** (`Laws.TakesUp`, `Laws.Whitened`): the eye takes the light on level ground for white. [CIECAM02](https://en.wikipedia.org/wiki/CIECAM02)
  gives the share of the way it goes, `D = F (1 − e^(−(L + 42)/92) ÷ 3.6)` with L in cd/m² of the ground, F = 1 in the open (0.8 in the dark round a
  lamp or a fire). That is all of it by day, 0.91 at sunset and 0.82 from dusk on. Each kind of cone adapts for itself (Bradford's transform), brightness stays
  as the table has it, and white is the light on level ground at each land's own noon. So noon looks as before, and so does the moon, whose light has the same colours.
  Under a low sun the warm rays and the blue shade differ as much as before. Until 26 December ground after sunset got the blue of the sky undiminished: blue over
  green was 1.32 where noon has 0.92, and sand at 18:15 read as snow. Now it is 0.99. From 6° below the horizon the rods take over. Closed cloud keeps its own white (**by eye**).
- **Panes** mirror `0.08 + 0.92 (1 − cos)⁵` of what lies before them (Schlick's form of Fresnel's law, `Glaze` in `Glazing.shader`), the angle from straight on:
  each face of glass with an index of 1.52 gives back 4.3 %, and a pane has two. Until 26 December it was 28 % straight on. **By eye:** the painted picture they mirror.
- **Marks on walls and ground** (`Marks.shader`: bullet holes, scorch, blood): their colour is what they reflect, and the light is `LandLight` and
  `LampLight`, as for the ground they lie on. Until 26 December it went on screen as it was, bright enough for noon: in the shade of a house the dust
  round a bullet hole shone about six times as bright as the wall, by calculation. The colours were divided by the noon light they were painted for (2.35 on level sand
  that reflects 0.376, 1.35 on a wall, **by eye**), so in the sun they look as before. Their edges break up in grains of 12 and 3.5 cm (**by eye**).
- **Large clouds at half size** (`FieldEffects.Large.cs`, `Billows.shader`): a film is 512 dots wide. A cloud that stands wider than that on the
  screen has nothing finer to show, so it is drawn at half the width and height and laid over the picture. Every place looks at the depth
  there, which on level ground lies right between that of the four dots around it. Where it is off by more than 12 cm, the least depth over
  which a cloud ends against a thing, something ends between the dots, and the clouds are drawn there at full size: 1.4 % of the smoke around a
  house, a pole and a barrel. Against full size, by software at 3024 × 1834 (invented scenes): on the mean .2 to .4 of 255 steps, at most 4.4 in 99.9 % of places.
  Clouds of 200 to 360 dots would differ by up to 20. What overlaps keeps its order, and a smoke screen always stays at full size.
- **Shadows of thin things** (`SinkAlongLight` in `Grove.shader`: men, vehicles, walls, nests, camps, fences, trunks): the pipeline keeps a face from shading itself
  by sinking it 1.25 cells of the shadow map × (1 − c), with c the cosine between face and light. At a cell of 0.11 m, from about 150 m away, that is as much as an arm
  or a sandbag is thick. Now the face moves (1 − c) ÷ c as far along the light, the same depth with the outline left whole. c counts as at least
  max(0.25, min(sin h, 1 − sin h)) for a sun h high, **by eye**, so that a shadow stays at the foot of what throws it. Worked out with the sun at 20° (`Logs/effects/thin-shadows`):
  a man throws 1.48 m² of shade and showed 0.83 up close, 0.96 from 150 m and 3.78 from the highest view; now 1.45, 1.51 and 1.17. A metre of sandbags
  throws 2.69 m² and showed 1.71 from 150 m; now 2.66. Flat armour takes the sun as before. Leaves keep the old way, their shade was matched with it.
- **The shadow of dust and smoke** (`PlumeShade` in `Weather.shader`): a cloud that holds back the share c of the sunbeam leaves level ground `1 − c × sun ÷ (sun + sky)`
  of its light, colour by colour, with the sun and sky the ground is lit by (`LandLight`). So the sky's blue stays, as in the shadow of a house. Until 29 December
  it took the same share of every colour, and sunlit snow turned yellow under dust too thin to see. By eye: a cloud's shadow is .62 as dense as the cloud looks (`Shade`).
  Several clouds over one place let `Π (1 − c)` of the beam through. So their depths `−ln (1 − c)` add up in a picture of their own (`PlumeDepth`), and the whole one is
  dimmed once by what they leave. Until then it was dimmed cloud by cloud and rounded down each time, by up to a 64th in red and green and a 32nd in blue
  (11, 11 and 10 bits a colour): behind four vehicles the worst twentieth of the sunlit snow lost a sixth of its blue against its red. What is under .6 % isn't drawn.
- **Dust and smoke in the shade** (`Burst` in `Weather.shader`): sun reaches a cloud where the shadow map lets it, and what wanders on inside it
  from grain to grain came from the same sun, so all of it takes that one share. In the shade of a house the sky and the ground around are left, as bright
  as `_FieldShade` has it by the hour and in the colour a shaded wall gets it (`WallShade`, the ambient light of `VideoSettings.Orbit`). Until 28 December that
  colour was a painted blue (0.87, 1.02, 1.2): in a street a wall had the same hue in sun and shade, and the dust before it was 1.5 times as blue over red. Until 26 December a quarter of the direct and all of the wandering sun got through. On a street
  at 8:45 three rounds of 30 mm left a khaki cloud of 142, 135, 117 over asphalt of 67, 74, 79; half of its light was sun that didn't shine there.
  How much sun and sky then come back follows from the cloud's own colour. A deep cloud that gives back the share R of even light gives back `H²` times what single
  grains would, with `H = 1 + R` for light at 60° ([Hapke 1981](https://doi.org/10.1029/JB086iB04p03039), his fit of Chandrasekhar's function). So `1 − 1/(1 + R)²` of it has met more than one grain: 17 % in black earth, 56 % in pale dust. That light has
  wandered through the cloud and takes the mean of the sun on half the cloud around (`Wandered`), so the edge of a shadow across pale dust is metres wide and across black smoke it is sharp. The sky's light on a plain face of a deep cloud,
  halfway in and halfway out again, is `∫ e^−t 2E₃(t) dt = 2 ln 2 − 1` = 0.386 of what falls on it; our films have 0.39 in the middle of a puff. So a fold `x = open ÷ 0.386` as open as that face gets `x / (1 + R (x − 1))` of a wall's light,
  the light that neighbouring folds hand back included. A denser cloud than the film's lets light from the sides and from above less far in. From the front it does not matter: the eye sees less far in by the same share
  (`∫ e^−2kt k dt` = ½ for every density k), so what faces the lens stays as bright. Until 28 December a cloud twice as dense kept half of that light, and young dust with the sun behind the camera was up to a sixth too dark.
  Until 27 December the sky's part was a sum of three shares set by eye, a third darker on a plain face, with a blue rim. In a photo of
  [dust across the shadow of a building](https://www.flickr.com/photos/90822422@N00/402701044) the sunlit side is 2.5 times as bright as the shaded one and 1.4 times as red over blue. Pale dust in the game had 1.5 and 1.8, dark earth 3.4 and 2.0; dark earth now has 2.0 and 1.5, in the afternoon at Foundry.
  The films hold the light from the right, the left, above and the front. From below, where the sun is for the back-blast of a launcher that fires towards it and
  for any cloud with the sun low behind the player, it follows from three of them: light fades as `e^−depth`, and a cloud is taken to be as deep up and down as from side to side, `s = right + left`.
  Where the light from above has gone through `u`, the share `s / (s + 2u)` of that depth lies below (`UnderLight`): all at the top, half in the middle, and always some.
  In the films of a jet and of a puff that light is on average as bright as the same sun from above (0.26 to 0.51, the first moments of a jet up to 0.12 brighter), with 0 to 5 % of it white. The plain difference `s − u`
  is nought in every deep fold and left 22 to 27 % flat white. Before 28 December it counted as light from behind, which gave half, and a disc of flat grey.
  How bright the sun or moon is on a cloud (`Beam` in `Weather.shader`): by day as before, nearly even, for the lens follows the hour. In less light the noon's full sun times
  how much darker the picture draws the ground, `Laws.Lamplit` over the 1.6 it has at noon, and never more than the beam has against the noon sun's. So pale dust in the open is to the ground
  under the moon what it is at that land's noon: 1.15 and 1.12 times as bright on Red Salt, 0.93 and 0.89 at Foundry, by calculation for a fold turned to the light. Until 28 December no light below a fifth of the noon sun's
  reached a cloud at all: under the moon it was 0.30 and 0.66 times, and dust from a rotor or from wheels read as black smoke. A smoke screen keeps its own look.
  Small puffs (`Smoke`: chimneys, embers) take the sun where it reaches them and a wall's share of the sky. Until 27 December they kept 20 to 55 % of the sun in full shade, and all of it from afar.
- **Night vision** (`Laws.Rods`, `VideoSettings.Orbit`): below 0.01 cd/m² only the rods see, above 4 only the cones, between them
  `s = 3t² − 2t³` with `t = (log₁₀L + 2)/2.6` is the cones' share. Rods know no colour, and what they show looks blue, at x = y = 0.25
  ([Jensen, Shirley and others 2000](https://www-old.cs.utah.edu/docs/techreports/2000/pdf/UUCS-00-016.pdf), who chose that point themselves;
  [Khan and Pattanaik 2004](https://doi.org/10.1167/4.8.316) explain it by rods feeding the blue cones' path, not read, only cited).
  Moon and moonlit sky have the colours of sun and day sky and take on that blue by the rods' share on open ground (albedo 0.26): none until
  30 lx, two fifths at 3.4 lx, all of it under the moon. The light of lamps and fires on the ground goes the same way, by the lux of all the light
  there (`Kindled`): warm near a fire, without colour where it is as weak as the moon. With fires in the picture the eye holds on to the flame
  (`Laws.FireLens`), and an eye that is used to a flame doesn't see with its rods. So by the same share, one minus the light of the hour over all the light on
  the ground that shows, the blue goes and dim things are grey (`_FireEye`; `SkyFill` for smoke, glass and haze keeps the cool of noon's shade). Until 27 December
  the brightness followed the fire and the blue did not: beside a burning vehicle pale smoke was pink where orange met that blue and violet below. In the bench, fires
  that give the ground 4.5 times the moon's light take 78 % of it: blue over red in the darkest tenth of the smoke goes from 2.1 to 1.1. Moonlight on ground and walls keeps its blue. Flames and lit panes themselves keep their colour. **By eye:** what is no brighter
  in the picture than moonlit ground loses a fifth of its colour, not all of it, and what a lamp makes four times as bright loses none.
- **Set by eye:** the noon at 59°, the colours of the haze at sunset and at night (taking its light from `_FieldShade` like glass and smoke gives Red Salt's night within 12 %, but a sunset haze twice as bright, and nothing for the side of the sun; it covers a few percent of a battle picture), and 0.4 stops by day and 0.25 at night by which the lens closes. The light on walls below the horizon is ground with an albedo of 0.26.

**A room behind a hole.** What comes in through the windows, the holes and the lost corner, in lumens, lands somewhere on the walls, floor and ceiling and is thrown about
until nothing is left ([Sumpner's principle](https://discovery-pp.ucl.ac.uk/id/eprint/1569419/1/LJ%20Oct_PP16-19..pdf)): every square metre gets the lumens ÷ (A × (1 − ρ)), with ρ = .5 for a lived-in room
(`Laws.RoomLight`, **by eye**). A place on the floor sees the sky through a hole by the [configuration factor of a rectangle](https://thermalradiation.net/sectionb/B-3.html) (`Laws.SkyThrough`, equal to a
numerical integral to five digits): .102 of the open sky under the middle of a hole of 1.44 m in a ceiling at 2.4 m, .012 where the camera looks, which leans 37° and sees the floor 3.7 m aside. The sun comes in
only where no neighbour stands before it, by the slope of the roof. At night one bulb lights a storey in the hours of `Laws.Awake`, and flames light it by `Laws.FlameCandela`. Once the player
opens the house to look in, it is lit to be read, as before (`Indoors` and `RoomLight` in `RoofHoles.cs`, picture only).

- **Haze:** the picture fades over depth by Koschmieder's law, the same form as sight (`Laws.Extinction`), at 10 km visibility on Red Salt and
  5 km on Foundry. The picture counts map metres from the middle of the view on. Sight counts four times as many (`Person.FootScale`)
  with optics calibrated in 10 km haze and a separate [weather limit](#dust-walls-and-morning-fog).
  Driving, riding and at the gun the picture is clear over .6 of what the view reaches (154 m, 230 m at the gun) and goes into the haze from
  there to its end (`FieldCamera.Air`). **By eye** (`ClearShare`): the ramp began at 25 m before and hid 76 % of a house at 200 m, far more than
  any clear day's air. The end stays, for the picture ends there. The morning mist and the dust wall keep the look the old ramp gave them.
  Smoke, dust, fire and sparks fade by the same share as the ground behind them (`Haze` in `Weather.shader`, worked out at the
  corners of each picture). Left out so far: the smoke wall of vehicles and squads, and the shadow a cloud throws.
- **Land past the border:** the lens opens until the whole field is in the picture (`FieldCamera.Farthest`). Turned aslant in a 16:9 window it then sees 1.36 widths
  past the middle of the map, so the land runs on for 1.2 widths beyond the border (`Landscape.Country.Reach`; `reach` in `Art/ground.py`): 1,536 m on Red Salt and Foundry, 3,072 m
  at Fallujah, with its real streets, houses and river. **By eye:** a veil of 30 % at the border, half of what is left lost to the haze for every 0.6 of a width, and all of it from
  0.85 to 1.15 widths (`ValleyMist`).

Flares follow the clock from 18:00 to 06:00 except on Rimewater, where they follow sunset and sunrise. Sight follows the light of the sky and nearby sources.

## Measured prices

[Prices.cs](../Tools/Prices.cs) reads complete tab-separated RESULT, MADE and KILL rows from the same build.
Use both maps and both seats with equal starts per ordered pair. Compile the tool with the simulation
that made the records. Pass the raw files as arguments. A scoreboard alone has no delivery or loss credit.

For a fighting class and army, divide the sum of hostile soldier replacement costs and destroyed hull
prices credited to it by the number fielded, including starters. Count neither wounds nor friendly fire.
Use each other army's own ratio once, regardless of how often it bought that class. All four quotes use
the prices in effect during the series. Apply the 15% test before rounding. The tool prints a proposed
price tuple and the matching roster initializer in U.S., Russian, Chinese, Rebel order. Each input gives
old price, fielded count and total credit. The roster calculates the tuple once, without reading logs in play.

The law measures the whole team, including the effect of its optics. No separate night surcharge.
Retain the existing row if an army lacks deliveries or credit. Check sparse samples and opportunity to
fire before adoption. A cheap ride, treatment or construction has no comparable destruction credit.
The recorder identifies the fighting side and class. It cannot distinguish a captured model from the
captor's usual issue or a runner from a rifleman among casualties. The historic tank and IFV run
covered 240 Town Control games to 4,500 points. Values per tank were 790, 731, 694 and 243.
IFVs gave 517, 508, 425 and 125. These rounded values are historical, never inputs to the next run.

## Dust walls and morning fog

[`Weather`](../Assets/Scripts/Simulation/Weather.cs) gives the field and every planner one visibility in metres.
The match seed, district, dimensions and tick already travel together in replays and enter the LAN fingerprint.
The upper two bits of `PersonalKit.MixKey(seed)` select weather on one draw in four, unless the battle was set up as
clear or with its land's weather for certain (`MatchRules.Sky`). The low 16 bits choose timing
and the other 14 choose density. This frequency is a play choice. The guided opening uses clear seed zero.
The Storm opening (`BattleStart.Storm`) puts the land's weather over the field from the first step, a dust wall already
at its peak, with timing and thickness still drawn from the match seed.

- **Red Salt and Fallujah.** [NWS Phoenix, Waters, slide 2](https://www.weather.gov/media/psr/Dust/2016/WATERS_DustWorkshop_2016.pdf#page=2)
  gives 40 mph typical travel, or 17.88 m/s. [Rogers, slide 2](https://www.weather.gov/media/psr/Dust/2020/1_Rogers_Dust_Storm_Presentation_DustWorkshop2020.pdf#page=2)
  gives walls reaching 1,500 m, more than the picture draws. [Kok et al., 2012, §4](https://arxiv.org/pdf/1201.4353)
  place severe dust below 200 m visibility. Use the upper half of that interval, 100 to under 200 m, for 25 to under 50 map m.
  A crossing takes the field's projected length along the prevailing breeze divided by front speed, in map metres and battle seconds.
  The warning comes within the first crossing, 60 s before the leading edge arrives. One crossing to fill the field,
  one at peak and one to clear are the game's timing. The front travels with the wind while the rules use the same mean for both sides.
- **Foundry.** [NWS aviation guidance](https://www.weather.gov/zme/safety_cigvis) describes radiation fog lifting after a couple
  of hours of sun. [Dense fog](https://www.weather.gov/safety/fog-ww) often brings visibility below a quarter mile (402 m).
  Start at 200 to under 400 m, hold that for 240 battle seconds (`Weather.FogStays`, a game scale: first contact comes
  after one to three minutes) and lift over the time of one to two daylight hours, 40 to 80 battle seconds by `Vale.SecondOf`.
- **One limit.** With obscured fraction `s` eased by `smoothstep` over each crossing or lift, mix extinction by
  `1/V = (1−s)/Vclear + s/Vminimum` since `Laws.Extinction` is proportional to reciprocal visibility.
  At most `V / Person.FootScale` map metres reach the observer, even for a tracked or magnified target. Weather never
  grants a sighting. The ordinary witness sweep checks again each tick. For play, flights turn back or stay down when
  that limit falls inside the on-station observation radius. The mix lowers the treble cutoff by dividing it by
  `1 + distance × Person.FootScale × (1/V − 1/Vclear)`. This is a listening cue, separate from atmospheric absorption and hearing.
  [WeatherChecks](../Assets/Editor/WeatherChecks.cs) exercises the curve, contact recovery, flight orders, approach to a town and replay agreement.
- **The picture.** [`DustView`](../Assets/Scripts/View/DustView.cs) and `Dust.shader` draw it from the same `Weather`: extinction
  `Laws.Extinction(Weather.Sight)` less that of the clear air, over the metres a look runs through the dust, `T = exp(−σL)`.
  From above, a place is as hazy as for the nearest of the player's own. The dust lies over the ground there in a layer that thins out
  by a factor of e every 5 m up, so that walls come out of it towards their eaves and roofs stand clear, and the gusts are those where
  the look enters that layer. At most 2.3 extinctions, .2 to 1.5 times that with the gusts and less of them near the player's own, so that it
  never goes blank (by eye, for play). The wall stands
  500 real m high, 125 map m by the scale sight has. That is low among real ones and set by eye: its crest stays in the
  picture until it is nearly overhead. The dust the wind lifts ahead of it thins out by a factor of e every 4 m up (`Blown`, by eye,
  just over the heads of men), so the wall and the sky stand clear above it. Air, wall and air lie one behind the other, and
  each adds its own light through what is before it. Seen from above, billows roll over the ground with the wall, the
  smallest at .8 of its speed (`Billows`). The largest bend the looks at the smaller ones, so none runs straight, and their slopes catch the sun or not (by eye). Its front is rounded like the head of cold air running out over the ground.
  **Beside houses** (`DustView.Lee`) the billows thicken and thin by the wind there, after the wind tunnel fits by Röckle and by Kaplan and Dinar as listed in
  [Bernard et al. 2023](https://gmd.copernicus.org/articles/16/5703/2023/gmd-16-5703-2023.pdf#page=20), eq. A1, A4, B1 and B4. For a house W wide across the wind, L long and H high the wind drops to .4
  at its wall from `1.5 W ÷ (1 + .8 W/H)` before it on, and what it carries gets thicker by as much as it slows down. Behind it stands still air for `R = 1.8 W ÷ ((L/H)^.3 (1 + .24 W/H))`,
  and out to 3 R the wind is `1 − (R/x)^1.5`. Both narrow to the sides like an ellipse and run out there. Dust is lifted by the cube of the wind. By eye: an even slope from .4 to 1, that .6 of the dust over a place was
  lifted right there, and how much of all this shows in the billows (.13 for each doubling). Trees, walls and slopes don't count, and many houses together
  count for no less than a quarter and no more than 2.5 times. Laid out at load; a house that falls has its own share taken out, .02 ms, .26 ms for the largest in Fallujah (Mono).
  Low dust rolls out ahead of it, `σ·e^(−h/9 m − d/(20 to 100 m))`, summed along the look: as thick at the foot as the wall itself and in the same light, so nothing
  changes at a step where the front passes over it. A shot lights the dust round it by the integral
  of `1/r²` along the look. By eye, for play and after photographs of haboobs: the shape and shading of the billows, an eighth of the light
  let through (`VideoSettings.ThroughDust`), full thickness from the first metre, and the wind rising to 3.5 times over the
  last 50 s (`Landscape.Rising`). Effects owns these.
  Where less than 3 in 1,000 of a thing's light gets through, a third of a step of the screen, it isn't painted (`DustView.Closed`). That is only so from the ground.
- **People in the dust.** `DustView.Front` shares the film's weather, sight and wind fade. The front reaches a man at
  `−Arrival − dot(position, Wind) / Speed = 0`. In `Performer.Dust` the cap gesture lasts three grip times, then a man
  free to rest beside a wall kneels after four. The lean uses one shoulder travel over the spine-to-neck span and half
  that on the march. The turn uses the same travel over one clavicle, scaled by how squarely the wind hits.
  These proportions and the chin tuck borrowed from cover are animation choices by Soldier animation. They change no orders.

## Sight

`Person.EyeHeight` traces from the observer’s eyes to the other person’s crown.
Standing eye height is 1.59 m. The kneeling estimate is 1.23 m, keeping the same
eye-to-chest spacing as the chest moves from 1.38 to 1.02 m. Prone eyes are estimated
at the midpoint of the model’s head (0.27 to 0.55 m). The top of the head comes
from `ShotPath`, 0.39 m above the upright chest or 0.55 m above ground when prone.
Heights follow the same change of posture as the chest. A carried casualty uses
the bearer’s height, a dragged or fallen one the prone height.

A lookout peers 0.05 m over the row in front of him. At the rifle he sees 0.17 m
over the bags supporting it. Resting below the bank uses the same low posture
as sheltering below a window (0.82 m, an estimate). Indoor eyes use the existing
1.32 m kneel and sight through a port uses the opening itself. Vehicle optics
keep their existing height. Reports carry no posture, so planning still uses
the standing height. A recent sighting can prompt a pinned soldier to look
again, but he must see his target again before firing.

For the first shot after a new contact, invert `P(t) = P∞ (1 − exp(−(t−td)/τ))` with
a fresh uniform draw per search. The observer and target’s match-seeded scan turns and the
observer’s search count select the midpoint of one of 65,536 equal intervals. A continuing
track, a remembered return without a new search and a witnessed relay spend no draw.
A clear, resolved target makes acquisition possible.
[Friedman, Mark and Skirlo 2019, p. 093103-3, eqs. 2–5](https://napl.gmu.edu/pubs/JPapers/FriedmanMarkSkirlo_OptEng-2019.pdf#page=4)
leave τ to measurement. Use 213 ms for the response delay td, the hardware-corrected
simple visual reaction time measured by [Woods et al. 2015, experiment 1](https://www.frontiersin.org/journals/human-neuroscience/articles/10.3389/fnhum.2015.00131/full).
It is a motor response proxy. The gun still needs to settle. For one searched field use
`τ = 3.4 / P∞` seconds ([Nicoll and Hsu, IDA P-3036, p. II-4, eq. II-2](https://archive.org/details/DTIC_ADA297602)).
Their post-detection intervals (pp. III-22–23, fig. III-17) concern revisits to a detected target.
They give no smaller search field for a different person in the same opening. Keep one field.
For a ratio `x` of resolved to required cycles (effective reach / distance), use
[`P∞ = 1 / (1 + x^−(2.7 + 0.7x))`, equation 17](https://www.sciencedirect.com/science/article/pii/S1000936124004618).
That gives 6.8 s at the recognition limit and falls towards 3.4 s as a stationary target grows.
A target more than about twice as large as it needs to be draws the eye by itself: there `τ = 6.8 / x` seconds
(Lawson, Cassidy and Ratches 1978, given in [Sjaardema, Smith and Birch 2015, SAND2015-6368, pp. 11–12, eq. 5](https://www.osti.gov/servlets/purl/1222446)),
and `SearchSeconds` takes the shorter of the two. Both give 6.8 s at the limit.
One look searches one field. The sweep below already accounts for the fields of a magnified optic.
The map compresses distance only. The same clock applies to both sides, independent of who issues orders.
A crew sees all round, but it searches one sector at a time: the 50° its gun's sight sweeps, centred on the bore (`Laws.WatchedSector`,
the sector the optic table below already uses). A target in that sector takes τ. One anywhere else gets the sight for 50° of 360°,
so τ is 7.2 times as long. The wait is exponential and has no memory, so each look of `n` ticks finds him with `1 − exp(−n · 50/(360 τ))`
(`Laws.SweepChance`, drawn in `Person.Finds`) and nothing needs to be kept between looks. A squad shares one draw per look, because it stands
in one field of the sight and the sweep passes all of it or none. For the same reason whoever stands beside the last target in the picture of a vehicle's sight
is no new search (`Person.InPicture`): the gunner reacts and lays the gun. The picture is the watched sector divided by the sight's power, about 14° for the
3.5× of a gunship. What a crew is engaged with holds its gun, and
so its sector. A crew that steps out for a look at a reported enemy keeps its gun on his place. Whoever shoots at the hull, stands where its fire comes from, flies, or is the ordered target is found at once.
Sharing the time equally over the circle is a simulation assumption; a real commander looks more often where he expects somebody.
A squad that sneaks more than 12 m away takes the same time to find, in the watched sector τ, elsewhere 7.2 τ: it moves slowly and low,
and nothing it does draws the eye. A squad already reported stays reported (`Person.Finds`).
Keep the initial sight report and familiar-contact memory. Divide τ by the relative conspicuity of transverse motion
from [Beintema et al. 2011, p. 9, fig. 8](https://publications.tno.nl/publication/104023/GnDGNR/beintema-2011-conspicuity.pdf#page=9).
This conversion from conspicuity to time is a simulation assumption. A tank side fills
more of the eye than its front. Weapon settling and memory still apply separately.

A cycle has two bars. For each instrument solve the small-angle equation
`R = M D 60 (180/π) / (2 N θ)` in metres, then divide by `Person.FootScale`.
Use three cycles across the square root of visible area for a person
([Bijl, Valeton and de Jong 2000, p. 97 §2](https://publications.tno.nl/publication/34607381/r8aY8k/bijl-2000-tod.pdf#page=2)).
A vehicle report reveals its type, so require eight cycles on its smaller projected dimension
([Miller and Wiltse 2003, p. 2 table 1](https://www.rti.org/sites/default/files/resources/rtipaper_montoya03-03.pdf#page=2)).
Whatever flies has to be told from no tank or truck, so what kind of thing it is, is enough: recognition at four cycles
in the same table instead of identification at eight. It is seen twice as far off (`Laws.SkyShare`). An attack helicopter used to
kill men at 150 to 250 m who had a clear line to it and saw nothing.
These are deterministic thresholds, with the existing memory for a continuous track.
The model uses `Width` and `Skirmish.TorsoHeight`. `Silhouette` accounts for kneeling and `Opening` for the sill and boards.

[Ikeda, Noda and Yamaguchi 1983, p. 28](https://www.jstage.jst.go.jp/article/jlve/7/1/7_1_1_28/_article)
give bar width in arcminutes as `θ = 1.7 C^(-1/3) (1 + 0.85 C^(-1/5) L^(-1/4))^4`.
Use percentage contrast `C = 24 exp(−ln(20) R / 10000 − optical depth)`.
The 24% is woodland cloth against woodland in [Beintema, Toet and de Vries 2011, pp. 7–9](https://publications.tno.nl/publication/104023/GnDGNR/beintema-2011-conspicuity.pdf#page=7).
The 5% visibility convention is [NDBC 2009, C.3](https://cdn.ioos.noaa.gov/media/2017/12/ndbc_handbook_automated_data_quality_control_2009.pdf#page=63).
The light-haze boundary is 10 km in [Tobin 2019, p. 34 table 2.2](https://www.ros.hw.ac.uk/server/api/core/bitstreams/f9abb348-21d2-422d-9abd-c0b30431c04b/content#page=47).
Use `L = 0.26 E / π` on open ground for the district's sun, sky and moon plus local illuminance E in lux.
Cap at the daylight example `L = 1000 cd/m²` from
[Ixtaina et al. 2015, p. 8 fig. 11](https://digital.cic.gba.gob.ar/server/api/core/bitstreams/c3e8d6cb-e239-4888-adf6-6c0746bc2e08/content#page=8).
Ikeda alone underestimates the range at moonlight. Anchor the naked eye at 85 real metres (21.25 map m)
under a full moon overhead, using [HumRRO, Moonlight and Night Visibility](https://archive.org/details/DTIC_AD0438001)
and [Taylor, Moonlight I](https://archive.org/details/DTIC_AD0627217). Interpolate in resolving power
`1/θ` at 24% contrast between that and daylight, scaling proportionally below it. This is an estimate.
The game's 35° moon gives about 14.3 map m against a standing man.

Goggles offer an alternative to daylight glass under that moon. Use the midpoint of the 20/35 to 20/40 acuity
band after adjustment training in a [trial with 218 aircrew](https://pubmed.ncbi.nlm.nih.gov/7980329/).
Scaling the naked daylight range by `20/37.5` gives 69.8 map m. This is a proxy for trained use,
with no added magnification from binoculars. Built-in thermal sights keep their own reach.
For a personal thermal, take the greater of the lit daylight sight and the unlit 1× sight.
The 1× power is a game estimate. `InfantryKit.Night` assigns devices by slot. A post uses its occupant,
staff use the best device among members still reporting, and an unidentified slot in an enemy report
uses the mean reach across the team's issue. Terrain, concealment,
apertures, silhouette and smoke still apply. See [night equipment](ROSTER.md#night-equipment) for issue.

For a [vehicle sight with a published identification distance](ROSTER.md#vehicle-night-sights),
`Laws.Optic` converts the range against a full vehicle to the common sight reference once.
The night channel reaches `min(Clear, vehicleMetres / Person.FootScale / VehicleScale)`.
`Reach` uses the better of that and the daylight channel at the available light. The usual
target size then applies once. At the 1:4 sight scale, the T-62's 800 m gives 200 map m
against an unobscured full vehicle. Active infrared assumes a working lamp and gets no thermal
contrast benefit. The lamp itself has no separate detection model. The Typhoon's 1,500 m
would give 375 map m, limited here by its daylight search range of 216 m.

Flares, powered street lamps, base porches, burning windows, rubble, vehicles and wrecks add light at the person
only on a clear ray. Use the flare's real height, the lamp's drawn dimensions and the flame luminance law.
Flame size from vent, rubble or hull width and half fuel for a wreck are estimates. The map overlay and staff estimates
use ambient light so they cannot reveal unseen fires. Actual contacts use the local light for every observer.

A visible muzzle flash is a luminous target. Use the [firelight](#firelight) surface luminance of 648 cd/m²,
equivalent in the sight equation to `E = π × 648 / 0.26` lux (`Laws.FlashLux`). Only the firer gets this cue.
A flash in a window uses the existing backlit contrast of 92% instead of 24% on the same visible area,
capped at a standing silhouette. A narrower slit still reduces recognition. Smoke and walls still interrupt the ray.
The existing `FlashMemory` represents how long a glance can pick up that cue after firing, not how long the light burns.
Treating a flash as a flame over the resolved area is a game estimate. Suppressed rifles in the [roster](ROSTER.md)
get no extra flash light. A lookout dipping below a sill may retain a personal sighting for its existing
`ContactMemory` only at the same position and opening, with an otherwise clear view. This grants no new sight.

Hedges and hawthorns hide and stop nothing. Every metre of ground under their leaves holds the height they grow to
(`Art/autumn.py`, `scrub`: hedges 1.6 to 1.9 m high and 1.7 m deep, hawthorns 1.3 to 2.2 m and 2.1 m across, at full size
and scaled with the plant). A look adds up the metres it runs below those heights, leaving out what is within 2 m of the eye,
because whoever is at a hedge looks through its gaps. `exp(−G · LAD · m)` of it gets through (Beer and Lambert, as used for
leaves by [Kent and Bailey 2024](https://par.nsf.gov/servlets/purl/10521256)), with `G = 0.5` for leaves turned every way and
`LAD = 2.8 m²/m³`, the leaf area of the drawn plants (2.4 to 3.8). The eye's reach takes the root of that share, as it does
for an opening (`Laws.LeafShare`, one law for the rules, the preview, the sighted ground and the time a search takes).
[Lang and others 2021](https://doi.org/10.3390/rs13214455) measured the same exponential fall of a free line of sight in
woodland with and without its undergrowth. The metres are counted in one-metre cells, so a hedge is one or two deep.
On Foundry, of places behind a hedge or bush where a crouched man could be seen from 50 m, he now is in one of six.

The contrast assumptions for cover, camouflage and backlighting live alongside `Eye`.
`SmokeRanges` tabulates attenuated range relative to clear range for a person.
The cloud already integrates density along the actual ray, including dust. The sight table
does not estimate infrared transmission or the colour of individual pixels.

| Situation at daylight unless noted | Previous personal / camera, m | Shared, m |
| --- | ---: | ---: |
| Standing in the open, daylight | 130 / 130 | 130.9 |
| Crouched | 104 / 119.6 | 106.9 |
| Prone in the open | 71.5 / 106.6 | 67.8 |
| Prone behind cover | 51.5 / 98.9 | 52.1 |
| 0.86 m sill, then boarded slit | 80.1 / 80.1 for both | 80.4, 44.6 |
| Roof, clear of parapet | 110.3 / 110.3 | 130.9 |
| Crouched crossing, radial motion | 130 / 130 | 106.9 |
| Crouched, sneaking broadside, regular / scout, sniper and raid team | 96.2 / 75.4 when moving | 91.8 / 62.8 |
| Crouched firer, unsheltered | 117 / 124.8 | 130.9 |
| Standing, smoke depth 0.25 | 130 / 130 | 119.2 |
| Truck or tank, front or side, height limiting | 130 / 130 | 132.3 |
| Line soldier watching from cover or at a lookout | 150 plus 4 per storey metre or 152 | 169.9 |
| Recon sector, 50° | 240 | 233.2 |
| Squad gun with local cue, crew gun, fixed gun | 150, 160, 200 | 165.4, 165.4, 213.9 |
| M110, rested at roof, companion, guided launcher | 220, 262.3, 170, 220 | 219.6, 249.9, 169.9, 224.0 |
| Tank, US / Russian, against a person | weapon range + 15 | 353.2 / 335.8 |
| Bradley / BMP-3, against a person | longest weapon + 15 | 224.0 / 261.0 |

Use the acquisition setting. The sweep model shares dwell across fields with `M = power / √fields`.
Field counts are search assumptions tested against the sight, crew and recon checks.
A 50° sector takes seven 8° fields, or fourteen for two rows. A full watch doubles that.
A rested weapon scans a narrower sector. A tank gunner searches along the gun axis.
No timings, visibility distances or kit availability are claimed as field measurements.

- [US Army FM 44-43, appendix G, binoculars and ISU](https://www.globalsecurity.org/military/library/policy/army/fm/44-43/Appg.htm) gives 7×50 binoculars and 4× acquisition on the Bradley.
- [Army Technology, M1A1 and M1A2 thermal sight](https://www.army-technology.com/projects/m1a1-2-abrams-main-battle-tank/) gives 3× wide for the Abrams gunner. [Przeździecki 2017, Sosna-U](https://zbiam.pl/artykuly/t-90m-nowy-czolg-rosyjskiej-armii/) gives 4× and 12° for T-90M. [FAS, BMP-3, Namut option](https://man.fas.org/dod-101/sys/land/row/bmp-3.htm) gives 3× wide.
- [Small Arms Review, M110 and its Leupold sight](http://archive.smallarmsreview.com/display.article.cfm?idarticles=259) gives 3.5–10×. [Popenker, QBZ-191, sights](https://modernfirearms.net/en/assault-rifles/china-assault-rifles/qbz-191-2/) gives 3× and 4–15×. [Zrak, M76B specifications](https://www.zrak.ba/?product=on-m76b) gives 4×. [Cosby, US Army 2023](https://www.army.mil/article/270462/revolutionizing_soldier_firepower_u_s_army_adopts_next_gen_weapons) gives 1–8×.
- [ELCAN Specter M145, p. 2](https://www.livioptik.com/Documenti/ELCAN/SpecterM145_OpticaL_Sight.pdf#page=2) gives 3.4× and 8°. [Javelin CLU, table 1-2](https://www.discountpdh.com/wp-content/themes/discountpdh/pdf-course/introduction-javelin-anti-tank-close-combat-missile-system-engineering.pdf#page=20) gives 4× by day.
- [DJI Mavic 3 Enterprise specifications, Wide and Tele Camera](https://enterprise.dji.com/mavic-3-enterprise/specs) give 24 and 162 mm equivalent. Use their ratio for all patrol cameras and retain the 144 m mission footprint.
- **Air contacts.** Both feeds use `Skirmish.AerialSight` and `Look.GroundView`. A room hides its occupants except at an open, facing window with a clear line to the person. A roof uses the person's position on the deck. The paid feed looks from the station at `Sortie.SightHeight` (21 m) within 240 m. Where the aircraft is drawn is another matter, see “How high things fly”. The patrol uses its own position, height and optics. These heights and footprints are game choices. `LanStateChecks.AirSupport` checks the window from both sides, ducking, the roof, smoke and a wall interrupting a track.
- Proxies pending better data are the M145 for crew guns and light mounts, M76B for SVD, Javelin for Kornet, Bradley for ZBL-08, Sosna-U for Type 99 and a 3.5× day optic for T-62. Drivers and patrols search with unaided vision.

## Helicopter flight and landing

[Flight](../Assets/Scripts/Simulation/Laws.Flight.cs) uses SI units, seconds of battle time, angles in degrees and [sea-level density](https://ntrs.nasa.gov/api/citations/20030033031/downloads/20030033031.pdf#page=57) 1.225 kg/m³. [Movement](../Assets/Scripts/Simulation/Helicopters.cs) spends spare power on height before speed. The commander uses the resulting vehicle speed. The displayed body, burn rate, blade angle and wash read the same flight state.

* **Power.** [Seddon §§3.6, 5.3.6 and 7.3–4](https://www.aerostudents.com/courses/rotorcraft-mechanics-and-design/SeddonBasicHelicopterAerodynamics.pdf#page=60) gives the inflow relation `vi √(V² + vi²) = T/(2ρA)` with thrust `T = mg/cos(bank)`. Add induced power `1.15 T vi`, rotor profile power and drag power `ρ f V³/2`. Approximate drive and accessory overhead by interpolating from 15% in hover to 8% at maximum speed. Divide spare rotor power by weight for climb. Along-track acceleration is limited by spare power divided by mass and speed, and the tilt left after banking. Coning uses a generic Lock number of 8 and lift slope 5.7 per radian.
* **Engines.** Each [GE T700-701D](https://www.geaerospace.com/sites/default/files/datasheet-T700-701D.pdf#page=2) supplies 1,279 kW continuous. [Newman pp. 15–19](https://eprints.soton.ac.uk/171853/) supplies the 0.011 profile coefficient and 46.5 kg/h at no load for the reference engine. Interpolate fuel flow to 78 µg/J at rated power. For other engines scale that no-load flow in proportion to rated power. This extrapolates the T700 curve at equal fractional load. Fuel mass falls with consumption. Stores are included in mission mass, with no deduction yet on firing. At half hull health the aircraft loses one engine. With the crew alive a loss of power is flown down: see Gliding down and One engine out below. Only a dead crew or a hull shot through falls freely. There is no ground effect or transient rating.
* **Apache.** The [February 2026 E drawing](https://assets.publishing.service.gov.uk/media/699dbf47c497bac082bc75a3/701_AH-64E__Army_.pdf#page=2) gives 49 ft diameter, 58 ft 7 in turning length and 2,517 lb of fuel. Its diameter takes precedence over the 48 ft on [Boeing’s page](https://www.boeing.com/content/theboeingcompany/us/en/defense/military-rotorcraft/ah-64-apache.html), which gives the 6,838 and 10,433 kg masses and 150+ kt. Earlier airframes supply [0.0928 solidity](https://ntrs.nasa.gov/api/citations/19870015871/downloads/19870015871.pdf) and [41.60 ft² equivalent drag area, table 5.3](https://upload.wikimedia.org/wikipedia/commons/0/00/Construction_and_wind_tunnel_test_of_a_1-12th_scale_helicopter_model_%28IA_constructionndwi1094530925%29.pdf). The 3.5× wide sight uses [earlier TADS data](https://www.forecastinternational.com/archive/disp_pdf.cfm?DACH_RECNO=845#page=2) as a proxy.
* **Black Hawk load.** [Sikorsky](https://sustainability.lockheedmartin.com/content/dam/lockheed-martin/rms/documents/black-hawk/sikorsky-UH60M-brochure.pdf#page=4) gives a 19,398 lb mission mass and a 22,000 lb maximum. Mission mass includes four crew and eleven equipped troops. Remove 290 lb per empty passenger place and subtract the fuel already used. A rider still loads the aircraft until they release the rope. [Dimensions and cruise](https://www.lockheedmartin.com/content/dam/lockheed-martin/rms/documents/black-hawk/26-09010_UH-60M_Brochure_10.6.26.pdf#page=8) give 53 ft 8 in diameter, 64.80 ft turning length and 149 kt. Use 362 US gal from [FM 3-04 tables 5-1 and 5-2](https://aviation-assets.info/wp-content/uploads/ARN21797_FM_3-04_FINAL_WEB_wfix.pdf#page=125), [wide chord solidity 0.0909](https://rotorcraft.arc.nasa.gov/Publications/files/Shinoda.AHS04%20SpecConf.pdf#page=7) and [UH-60L drag area 35.04 ft²](https://rotorcraft.arc.nasa.gov/Publications/files/Yeo%26Bousman%26Johnson%20JAHS2004.pdf#page=7).

### Mission loads and rotor speeds

For the six aircraft below, [the flight law](../Assets/Scripts/Simulation/Laws.Flight.cs) starts with fuel, crew and every seat occupied. For transports, add 190 lb per crew member without bags from [FAA AC 120-27E table 2-3](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC120-27E.pdf#page=31) and the Black Hawk’s 290 lb per passenger to the empty mass. Fill internal tanks up to the mass limit at 6.7 lb/US gal. Attack aircraft include both crew and stores in the quoted gross mass. The Gazelle has no passenger places in this fit.

Cruise speeds precede [game scaling](#scales). Power is per engine. A takeoff or peak rating used as a fixed ceiling can overstate sustained climb. Main rotor speeds feed both flight and blade passage. Tail speeds drive [the visible rotors](../Assets/Scripts/View/Aircraft.cs) only.

| Aircraft and occupants | Mission mass, limit and fuel | Cruise and installed power | Rotor speed in rpm and limits of the estimate |
| --- | --- | --- | --- |
| [Ka-52](../Art/ka52.py) · 2 crew | [10,400 kg normal, 10,800 kg maximum](https://flank.bg/en/equipment/ka-52), including an estimated [1,800 L from the Ka-50](https://all-aero.com/2025/01/27/kamov-ka-50-ka-52/). | [260 km/h](https://flank.bg/en/equipment/ka-52). [2 × 1,790 kW VK-2500 takeoff](https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/161). The continuous rating is 1,305 kW each. | Both rotors use 313.1 in opposite directions, estimated from [VR-80 input speed and reduction on p. 11](https://www.aviationunion.ru/upload/iblock/89c/5mglpx79ky95anq0wdu7hychv7u03rx3/Konkursnaya-rabota-_VR_450_-AO-Reduktory_PM.pdf#page=11). Governed rpm is unconfirmed. No tail rotor. |
| [Mi-8AMTSh](../Art/mi8.py) · 27 aboard (3 crew + 24 troops) | 12,058 kg loaded. [Czech CAA pp. 7–8](https://www.caa.gov.cz/wp-content/uploads/2024/03/ZSLZ-Mi-8_Vydani-6.pdf#page=7) gives Mi-17 seating and Mi-8AMT empty mass of 7,055 kg with a 13,000 kg limit. [UTair](https://info.utair.ru/about/aircrafts/helicopter/mi-171-mi-8amt) gives 1,977 L. | 230 km/h from the civil AMT. [Mi-171A type certificate FATA-02023R, p. 4](https://web.archive.org/web/2024id_/https://www.favt.ru/public/ododoc/%D0%9C%D0%92%D0%97/%D0%9C%D0%B8-171%D0%90/TCDS_FATA-02023R_rev08_eng1.pdf#page=4) gives 2 × 1,700 metric hp continuous for the TV3-117VM, about 1,250 kW each. | [Mi-8 main 192 and tail 1,124](https://rus.team/articles/mnogotselevoj-vertoljot-mi-8) stand in for the military variant. [NASA’s Mi-17 table on p. 15](https://ntrs.nasa.gov/api/citations/20100012762/downloads/20100012762.pdf#page=15) lists 192 and 1,120. |
| [Z-10](../Art/z10.py) · 2 crew | Use the [7,000 kg maximum](https://www.mnd.gov.tw/en/File/44154#page=9) as the loaded mission. The Apache’s internal fuel fraction of maximum mass gives about 766 kg. Actual tank capacity is unconfirmed. | [230 km/h and 2 × 957 kW](https://www.planesportrait.com/post/singaporeairshow2024_z10), the upper end of the reported WZ-9 range. | Main 326 and tail 1,894 assume the Apache’s tip speed for both. The model uses [Shephard’s preliminary 13 m main rotor on p. 77](https://mags.shephardmedia.com/legacy-handbooks/MA2022.pdf#page=77). The airshow report gives 12 m. Both blade chords and the tail radius are visual estimates. |
| [Z-8L](../Art/z8l.py) · 31 aboard (2 pilots + 2 rope chiefs + [27 troops](https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/438)) | 14,638 kg loaded. Treat the [15 t class](https://defensemirror.com/news/27716/China_Unveils_Z_8L_Heavy_lift_Helicopter_Comparable_to_Russian_Mi_17) as the limit. Use the earlier Z-8’s 7,550 kg equipped empty mass and the [SA 321’s 3,975 L internal tanks](https://www.museehelico-alat.com/index.php/visite-virtuelle/super-frelon-sa321). | Earlier Z-8 data supply [the empty mass and 1,128 kW WZ-6 takeoff](https://www.globalsecurity.org/military/world/china/z-8-specs.htm) and [three engines at 255 km/h](https://www.airforce-technology.com/projects/changhez8transport/). | [FAA AC 36-2C, appendix V, SA 321 row](https://www.faa.gov/documentLibrary/media/Advisory_Circular/AC_36-2C.pdf#page=33) gives 207 main and 990 tail for the matching 18.9 m and 4 m rotors. Gearing, load and engine ratings are unconfirmed for the wide-body L. Chords are visual estimates. |
| [SA 342 Gazelle](../Art/gazelle.py) · 2 crew | Use the [SA 342L/M 2,000 kg maximum and 445 L internal load](https://man.fas.org/dod-101/sys/ac/row/gazelle.htm). | [SA 342L1 maximum cruise 260 km/h](https://www.forecastinternational.com/archive/disp_old_pdf.cfm?ARC_ID=1002#page=2). Use the [SA 342J installed limit of 440 kW, EASA R.125 pp. 8–9](https://www.easa.europa.eu/en/downloads/16524/en#page=8) for the single engine. | The same certificate gives 387 rpm for the main rotor. [SA 341G manual p. 162](https://uniforce-sog.org/wp-content/uploads/2024/07/0001708-eurocopter_sa341g_rfm_rev_02_1995-1.pdf#page=162) gives 5,774 fan rpm at 378 main, implying about 5,912 at 387 if the gearing is unchanged. Chords also come from the 341 family. |
| [UH-1H Huey](../Art/huey.py) · 13 aboard (2 pilots + 2 chiefs + 9 troops) | [Eleven cabin places](https://www.veteransosseowi.org/DocPDFs/e6f5b503-df2b-463b-ab97-94beaf6cd461.pdf#page=9) include both chiefs. A [5,285 lb empty example](https://www2.traviscountytx.gov/commissioners_court/agendas/2012/12/backup/Item_backup_20121211/vs20121211_item_05.pdf#page=32) leaves 845 lb of fuel at 9,500 lb gross, about 126 of [206.5 usable US gal](https://milviz.com/Online_products/Manuals/UH-1H_Flight_Manual.pdf#page=70). | [105 kt transport cruise, FM 101-20 §1-55](https://www.bits.de/NRANEU/others/amd-us-archive/FM101-20%2879%29.pdf#page=107). [FAA H7SO](https://openairdocs.org/tcds/H7SO) and [IA246 pp. 1–2](https://www.gov.il/BlobFolder/dynamiccollectorresultitem/ia246/en/israeli-tc_IA246%20TCDS.pdf) give the gross limit and 1 × 1,100 hp continuous, about 820 kW. | 324 main at the top of the powered range and 1,654 tail from [UH-1H diameters and tip speeds, appendix I](https://dspace-erf.nlr.nl/server/api/core/bitstreams/fc7a5d02-cce3-40a1-a0a6-b4566256fa88/content#page=16). |

For these six aircraft, equivalent drag area follows the [University of Maryland Triton study, fig. 11.1](https://vfs.umd.edu/assets/downloads/2007_triton.pdf#page=103). In square feet it scales with mission weight in thousands of pounds to the two-thirds power. Use the Vietnam-era coefficient 5 for the Huey and the 1980 trend 2.5 for the others. This estimates drag from size and era without wind-tunnel data for individual fits.

The Ka-52 shares one projected area between its two three-blade rotors. Profile power and coning use the combined blade area with a Ka-50 chord. Blade passage counts three blades per shaft. The common loss allowance approximates the coaxial drive without separately modelling rotor interference.

**Weapons and sights.** [VehicleLibrary](../Assets/Scripts/Simulation/VehicleLibrary.cs) supplies the gun and [MountSpec.Fit](../Assets/Scripts/Simulation/VehicleMounts.cs) supplies the exact visible stores, listed in the [roster](ROSTER.md). All racks share the launcher class and the Apache’s game clock of 34 ticks at 150 m. All pods use the game rocket entry. No new blast sizes. The three powered guns use the same estimated 26 mm animation stroke as the heavy roof gun. Only the visible barrel moves. The [M230 data sheet, p. 2](https://cdn.northropgrumman.com/-/media/wp-content/uploads/M230-30mm-Bushmaster-Chain-Gun.pdf-0#page=2) gives force, which cannot determine travel. The Ka-52 uses the BMP-3 autocannon rate of 330 rpm as a proxy. The Z-10 uses the helicopter cannon rate of 625 rpm and the shared 180-round autocannon allowance pending a reliable magazine figure. Its mixed fit and the Ka-52 mixed fit are gameplay choices. The Ka-52 and Z-10 use the Apache wide-field sight proxy. The Gazelle uses [3.2× wide daylight magnification, INF 223 p. 36](https://www.eeml.defense-nationale.gouv.ga/object.getObject.do?id=608&mime=file-mime&object=file#page=36) from the French M Viviane as a proxy without thermal vision. Its sensor has no gun magazine. Each empty rail removes a visible missile. The last missile still needs sight until arrival, and smoke can break the link.

### Ground launcher preparation

Whoever serves a launcher, against armour or aircraft, starts with it in his hands and carries the rifle of his army slung. The launcher comes first: he keeps it or takes it as soon as something for it is reported within its reach or about to be (`Skirmish.CallsLauncher`, the same `Person.ForLauncher` a raid team draws on), and then leaves people to the others. He changes to the rifle for people he can shoot at while nothing for the launcher is known, or once the last missile has gone, and keeps what he used last until the other is called for. Either way takes the `UnslingTicks` below. Called back halfway, he goes on from there. The preparation times that follow start with the launcher in his hands. [LauncherSpec](../Assets/Scripts/Simulation/Combat.cs) uses the original game estimates at 20 Hz, 12 ticks for RPG-7, 18 for PF-98, 40 for Kornet and 52 for Javelin. At the pressure threshold, `Person.KneelTicks` doubles that requirement. Pinning clears the aim. [CrewChecks](../Assets/Editor/CrewChecks.cs) checks the warning, concealment, interruption and recovery.

### Light launcher animation

Raid teams carry two light launchers and one air missile on the back ([roster](ROSTER.md#special-operations)). Rifle squads carry no launcher in battle. The soldier takes it off for what it is made for (`LauncherSpec.Suits`): a light launcher for armour, guns and a helicopter on the ground, the missile for aircraft in flight, neither for people on foot. Everything else he answers with his rifle. After his last round he has the rifle up again in the same `UnslingTicks`.

[LauncherSpec.UnslingTicks](../Assets/Scripts/Simulation/Combat.cs) is the animation team's estimate for one continuous movement. Slinging the rifle, reaching back, bringing the launcher round, preparing it and shouldering it take 0.55 + 0.40 + 0.55 + 0.80 + 0.30 seconds in the existing hand and sling poses. At 20 ticks per second that is 52 ticks before the weapon settles. This is an animation estimate. [Motion.TubeDraw](../Assets/Scripts/Simulation/Movement.cs) reads the preparation ticks, and for those who serve a launcher also the way back (`Person.SlungAt`). The soldier can begin on a recent personal or shared report of armour. A moving report beyond range qualifies when the distance beyond range is at most the reported vehicle’s class speed projected towards him times the draw duration. An engine report has no heading, so it gives no extra distance. Only personal aim permits a shot. A launcher team told to hold its fire uses the wait to power up the missile and shoulder it (`Person.Primed`). When the word comes only the 12 ticks of bringing a loaded tube on to the target are left, the same as for an unguided launcher, and they still double under pressure. Walking off or firing starts it again. Whoever was released together with him holds the first shot until the missile is away, for at most twice the launcher's full settling time, and never while being shot at. [FactionChecks](../Assets/Editor/FactionChecks.cs) checks interruption and retry.

### Shoulder-fired air defence

[LauncherSpec.For](../Assets/Scripts/Simulation/Combat.cs) uses the guided weapon range law, min(3,000 m, published reach) / 10. The [US Army Stinger planning range](https://api.army.mil/e2/c/downloads/2023/01/19/18849503/18-16-maneuver-leader-s-guide-to-stinger-handbook-apr-18-public.pdf#page=71) is 4 km. [Igla-S](https://roe.ru/pdfs/pdf_4908.pdf#page=1) and [QW-2](https://www.armyrecognition.com/archives/archives-land-defense/land-defense-2018/chinese-qw-2-manpads-missile-in-service-with-turkmenistan-army) reach 6 km. For [FN-6](https://g2webcontent.z2.web.core.usgovcloudapi.net/OEE/China%20Landing%20Zone/Chinese%20Tactics-ATP_7-100.3-Aug2021.pdf#page=219) we use the 6 km lower bound. All four therefore reach the same 300 m map limit. The operator must still see the airborne vehicle. The gunner answers people on the ground with his rifle, as his escort does. An explicit prone order keeps the launcher down outdoors until the operator can kneel or stand again.

The two-person team, one ready missile and one spare are common game choices. The operator owns the count, including the spare. A full missile costs the existing launcher charge of six stores. [Distribution](../Assets/Scripts/Simulation/Production.cs) draws missiles from depots or trucks, never from rifle reserves. The command post reads the last ammunition report. National anti-armour team prices are provisional until mirrored trials measure their value.

The four operators use the [guided launcher sight](../Assets/Scripts/Simulation/InfantryKit.cs) and timing as game proxies. These do not establish the equipment of any real team. A guard post must be within both sight and weapon range. The [commander](../Assets/Scripts/Simulation/Purchases.cs) considers a team after an airborne report and counts a queued team as committed. It bids two people and the removal of one gun vehicle under the common odds rule. The existing guided flight path, hit rule and launcher burst apply. Landing breaks tracking, and a round in flight continues to its last aim. No country-specific speed, altitude or mass adjustments are assumed.

### When a missile's motor lights

`LauncherSpec.LightsAfter` in [Combat.cs](../Assets/Scripts/Simulation/Combat.cs) is the time from the shot until the motor burns behind the round: the distance at which it lights over the speed it leaves the tube with. The picture (`FieldEffects.Lights`) and the sound (`FieldAudio.Report`) both read it. The shot carries its launcher, and whoever did not see who fired gets a shot without one. It changes no flight time and no hit.

| Launcher | Lights at | Speed | After | Source |
| --- | --- | --- | --- | --- |
| Igla-S, QW-2, FN-6 | 5.5 m | 18.3 m/s | .30 s | Proxy from the older missile of the same kind. Strela-2: [.3 s](https://pvo.guns.ru/pzrk/strela_02.htm). Its Chinese relative HN-5: [.3 s and 5.5 m](https://user.guancha.cn/main/content?id=1023374). No figure was found for the three themselves, only that the [FN-6](https://armyrecognition.com/military-products/army/air-defense-systems/man-portable-air-defense-systems/fn-6-china-uk) lights its motor at a safe distance |
| FIM-92 Stinger | 8.53 m | 18.3 m/s, estimated | .47 s | [FM 44-100-2, 3-8](https://www.theblackvault.com/documents/fm/fm20111/ch3.pdf): 28 feet. The speed is the Strela-2's |
| FGM-148F Javelin | 4.57 m | 18.3 m/s, estimated | .25 s | [FM 3-22.37, A-1](https://www.recoons.org/files/Doctrine%20and%20Training/Field%20Manual/FM3-22-37-Javelin.pdf): about 15 feet. The speed is the Strela-2's |
| RPG-7 | 11 m | 117 m/s | .09 s | [TRADOC Bulletin 3](https://apps.dtic.mil/sti/pdfs/ADA393159.pdf), read as a search extract. [Wikipedia](https://en.wikipedia.org/wiki/RPG-7) has 10 m and 115 m/s |
| PF-98 | 20 m | 246 m/s | .08 s | Its anti-tank round. [Speed](https://zh.wikipedia.org/zh-hans/98%E5%BC%8F%E5%8F%8D%E5%9D%A6%E5%85%8B%E7%81%AB%E7%AE%AD%E7%AD%92). The 20 m come from a search extract of Chinese articles that could not be opened, so they are weak |
| M136 AT4 | – | – | 0 | It is a [recoilless gun without a rocket motor](https://en.wikipedia.org/wiki/AT4) |
| RPG-26 | – | – | 0 | Its motor [burns only inside the launcher](https://issuu.com/dellvzla/docs/book-52484/s/13416921), read as a search extract |
| PF-89 | – | – | 0 | No published figure found, so it stays lit from the tube |
| 9K135 Kornet | ? | ? | 0 | Open. A [separate charge](https://btvt.narod.ru/4/kornet.htm) pushes it out of its container, so its motor probably lights outside, but no distance or time was found. It stays lit from the tube, in picture and sound, until there is one |

The 18.3 m/s is 5.5 m over .3 s, an average from the shot on. Speeds quoted for the Strela-2 at the tube are higher, 28 to 32 m/s, and would bring the Javelin and the Stinger down to .15 and .29 s.

### Motion, wash and landing

* **How high things fly.** A helicopter travels and fights `Laws.CruiseHeight`, 100 ft, above the highest thing under it and ahead. A [terrain flight summary](https://229.gitbook.io/229-hub/knowledge/army-aviation-fundamentals/rotary-wing-terrain-flight/terrain-flight-operations) puts low-level flight 80 to 200 ft above the highest obstacle when training with night vision. It is a second-hand summary, and the 100 ft are our choice within it, so that the machine stays in the picture. He keeps his height until it is 25 ft more than he needs (`Keep`), so he doesn't bob over every roof. Low means the old 25 ft: when the player says “Stay low”, on the way in to land or to the ropes, and for ten seconds at a time, by eye, when reported air defence would reach him at his usual height where he is or will be in five or ten seconds (`MindAirDefence`). The change between them is limited to `Laws.SteepSlope`, 15 degrees. Straight down he sinks at `Laws.SinkRate`, .4 of the speed at which the rotor blows air down in the hover, because the wash turns unstable from about half of it ([Johnson, NASA/TP-2005-213477, p. 12](https://ntrs.nasa.gov/citations/20060024029)). That is about 5 m/s for the Black Hawk. Scout and attack drones fly at 40 m, by eye, so that they stay in sight at 110 m of view. They climb and come home at the 6 m/s of the [Mavic 3 Enterprise](https://enterprise.dji.com/mavic-3-enterprise/specs) and dive at its 15, both with half as long again for a smooth start and end: 9.5 s and 3.8 s. The Reaper is drawn at 20,000 ft, by eye, inside the 50,000 ft ceiling of its [fact sheet](https://www.af.mil/About-Us/Fact-Sheets/Display/Article/104470/mq-9-reaper/). A real aircraft up there is out of every picture and its shadow is washed out, so only its missile is seen. The aircraft that is a weapon itself circles at 240 m and comes in at 45 degrees.
* **Motion and rotor.** Low flight uses [25 ft above obstacles](https://home.army.mil/rucker/2415/6026/6933/AVN_DIG_2014_07-09.pdf#page=31), [40 kt](https://safety.army.mil/Portals/0/Documents/ON-DUTY/AVIATION/FLIGHTFAX/Standard/Combined_Year/2003_Flightfax_Combined.pdf#page=65) and a [30° bank limit](https://tc.canada.ca/sites/default/files/migrated/tp9982e.pdf#page=32) as training-based game choices. [Turn radius](https://live.ocw.mit.edu/courses/16-333-aircraft-stability-and-control-fall-2004/9befd7ea465e31f9ff763c5587815264_lecture_1.pdf#page=7) is `V² / |g tan(bank)|`. Four blades at [284 or 258 rpm](https://safety.army.mil/Portals/0/Documents/ON-DUTY/AVIATION/FLIGHTFAX/Standard/2025/FF-Special-Edition-April-2025.pdf#page=6) give [blade passage](https://ntrs.nasa.gov/api/citations/19900012442/downloads/19900012442.pdf#page=5) at 18.93 or 17.20 Hz. The [Army Apache speed table, p. 6](https://safety.army.mil/Portals/0/Documents/ON-DUTY/AVIATION/FLIGHTFAX/Standard/2025/FF-Special-Edition-April-2025.pdf#page=6) lists 1,341 rpm for the Apache tail rotor. For the Black Hawk we use the [UH-60A model, NASA CR-181975, p. 12](https://ntrs.nasa.gov/api/citations/19900011123/downloads/19900011123.pdf#page=18) at 1,190 tail and 258 main rpm. [NASA TM-85890, p. 6](https://ntrs.nasa.gov/api/citations/19840015585/downloads/19840015585.pdf?attachment=true#page=12) gives a 39° trailing-edge-down limit. The [hover description in NASA CR-188715](https://ntrs.nasa.gov/api/citations/19910020812/downloads/19910020812.pdf#page=40) puts the surface about 40° down. We use 39° at full rotor speed for the low flight animation and interpolate from level during run-up. These are proxies for the M model. The [wide-chord prototype, table 1](https://upload.wikimedia.org/wikipedia/commons/b/b1/Time_domain_validation_of_the_Sikorsky_General_Helicopter_%28GenHel%29_Flight_Dynamics_Simulation_Model_for_the_UH-60L_Wide_Chord_Blade_modification_%28IA_timedomainvalida1094513406%29.pdf#page=22) stands in for the M blade. It droops 20° at the tip and sweeps 29.75°, which we round to 30°, and gives the tip stations and taper. The display compresses startup and coast-down. The rules assume governed rpm from liftoff.
* **Attitude and acceleration.** [ADS-33E-PRF §3.3.4, table VI, p. 68](https://www.robertheffley.com/docs/HQs/ADS-33E-PRF.pdf#page=84) gives Level 1 achievable rates in hover and low-speed flight. We use those rates as limits. Attack uses aggressive agility (pitch, roll, yaw 30, 50, 60 °/s), lift uses moderate agility (13, 50, 22 °/s). Each 50 ms step, `Laws.FlightTilt` limits the acceleration ramp to j = g q for each angular rate q in radians/s. Since angle = atan(a/g), that bounds the angular rate even as the aircraft rolls or reverses. The two components share a 30° thrust limit during attacks and evasion. Heading changes at the lesser of the yaw limit and a / max(speed, rotor radius). `Fly` integrates g tan(tilt) along each body axis. The picture interpolates the two simulated attitudes.
* **Attack runs.** A gunship attacks people and light vehicles in runs (`GunRuns.cs`). It turns at 18° a second: [ADS-33E-PRF §3.11.14](https://www.robertheffley.com/docs/HQs/ADS-33E-PRF.pdf#page=55), transient turn, asks for half a circle in ten seconds from up to 120 kt near the ground (`Laws.CombatTurn`). So the radius is speed / 0.314 per second, 127 m at 40 m/s with 52° of bank. It turns off when its circle would pass the nearest of them one hull length away, plus the way it flies while it rolls into the turn: `√((R+c)² − R²) + v²ω/2j` (`Laws.RunBreak`), 99 m for the Apache. It turns back as soon as the turn would leave it nose-on at the gun's reach, so each run has the whole reach. It leaves from the side that keeps it farthest from everybody reported. The height a steep turn costs is left out, because the source allows 50 ft. At armour it launches its guided missile in flight. The missile reaches 300 m and takes 2.25 s to settle, which is 90 m of flight, so it leaves about 210 m out: beyond a tank's roof gun (180 m) and an IFV's cannon (200 m). Then it turns off at once and guides the missile in on the way. An attack order stands while it comes round, also with the target out of sight. The turn must fit over the land. `Beyond` follows the circle from the present speed and bank, and he turns to the other side, or earlier, when this one would leave the field (`RoundTo`, `AtEdge`). In the turn the nose follows the way he flies. The nose comes round and stops with `Laws.Yaw`: it reaches the airframe's full yaw rate in one second. That second is set by eye, owner Helicopters.
* **Falling.** `Laws.Tumble` turns a helicopter nobody controls. It keeps the pitch, roll and yaw rates it had. A missile adds its momentum times the lever to the centre of gravity under the mast (`Laws.BlowTurn`, [10 kg at Mach 2.0](https://navweaps.com/Weapons/WMUS_Stinger_FIM-92.php) for every missile, no warhead, `Laws.MissileMomentum`; a round from a gun adds what `Laws.Momentum` leaves it at that distance, the same as against a hull on the ground). Radii of gyration are .131, .323 and .306 of the rotor radius in roll, pitch and yaw, the mean of the [UH-60A, table 3.1](https://ntrs.nasa.gov/api/citations/19940006440/downloads/19940006440.pdf) and the [AH-1S, table J-1](https://ntrs.nasa.gov/api/citations/19830001781/downloads/19830001781.pdf). Tail area times arm is .045 R³, from the same AH-1S table and the [UH-60A model](https://ntrs.nasa.gov/api/citations/19840020737/downloads/19840020737.pdf), with Helmbold lift slopes.
* **Tail rotor lost.** A killing round that strikes behind the mast cuts the drive shaft. The engine drives on, so main rotor power over its speed of rotation turns the hull against the rotor until it hits the ground. [CAA Paper 2003/1 §2.2](https://caa.co.uk/publication/download/12618) gives over 100°/s in the hover, perhaps 150–200. The law gives 129°/s after 1.5 s and 166°/s after 2 s for that Lynx. At 140 kn the paper shows 60° of slip and 60°/s after 2 s. The law gives 70° and a peak of 45°/s, with 30 % of the tail's hold left after the cabin's opposite push. That share is fitted to this one case. An [AW169 that lost its tail rotor in a slow climb](https://assets.publishing.service.gov.uk/media/64f73d429ee0f2000fb7bf1f/AAR_1-2023_G-VSKP_Final_Vol_1.pdf) passed 128°/s within about 4 s and peaked at 209°/s after about 7 s, with full opposite pedal. The law gives it 181°/s after 2 s with nobody at the controls, so it turns rather faster than the record.
* **Gliding down without an engine.** When the last engine stops (or the fuel is gone) and a pilot is alive, the air coming up through the disc keeps the blades turning. `Laws.Glide` balances energy: weight times sink rate plus the speed given up in the flare must pay for the power that level flight would need, and what is short or over comes out of the turning blades. They store slope ÷ (2 × Lock number) × blade loading term × radius, about 380 J per kg of Black Hawk. Their lift ends at a thrust coefficient over solidity of 0.15, and a run-on landing wants 15 kn or less while there is a choice ([Lee, NTRS 19860020337](https://ntrs.nasa.gov/citations/19860020337)). A pilot in cruise needs one second to act. In any other condition the rule asks only for his normal reaction ([14 CFR 29.143(e)](https://www.law.cornell.edu/cfr/text/14/29.143)), so up to 15 kn, the hover range of ADS-33E, `Laws.PowerLossTicks` uses the 213 ms of the first shot (`Laws.SimpleReaction`, see Sight). Checked against the measured steady descent, 0.66 × power / weight + 2.30 m/s ([NASA TM-78452, NTRS 19780012170](https://ntrs.nasa.gov/citations/19780012170)): the law gives 9.2 to 14.7 m/s for the eight aircraft, 10 to 23% faster than that line, so it is a little harsh.
* **One engine out.** A machine that still hovers on what is left flies home as before. One that doesn't may still hold its height at speed, where level flight takes less power. `Laws.HoldSpeed` is the slowest speed that leaves a climb of 100 ft/min, what [14 CFR 29.67(a)(1)](https://www.law.cornell.edu/cfr/text/14/29.67) asks with one engine out, and `Laws.TurnSpeed` the same in the steepest turn that carries. Loaded, an Apache needs 11 m/s, a Black Hawk 21, a Ka-52 28, a Z-10 29 and an Mi-8 32, and only up to 40 kn are flown here. `Laws.SpeedHeight` is the height it costs to get there: v²/2g for the speed and what the engines are short of on the way. The pilot flies home if that height is there and he then climbs over everything on the way. If not, he looks for clear ground beyond his braking distance that he still reaches over the roofs and trees, and comes down by `Laws.Glide` with the remaining power. Staged with one engine shot out in the hover, at 8 m/s and in cruise, eight headings each, all six twins, full: before, every loaded one was lost, also over open ground. Now all of them stand after a hover or slow flight over open ground. In cruise the strip ends sooner and 7 of 48 still hit the trees behind it. Over woods and houses most still crash, except an Apache from slow flight or cruise. Men on the ropes slide on while the cabin stays above them and in place, and the pilot comes straight down for them unless a house or a wood is below. A single-engine Gazelle or Huey glides as before.
* **Touching down hard.** Up to `Laws.GearLimit` nothing happens. The hull must keep its cabin up to 42 ft/s downwards and 40 ft/s along the ground against something solid (MIL-STD-1290). In between the share of the hull lost follows the energy (`Laws.LandingDamage`, `Laws.CrashDamage`). Each man in the cabin is hurt with that same chance, and everybody is out of action beyond the hull's limit. That the two shares are equal is an assumption. What speed is left runs out on the grip of the ground, or ends at the first obstacle. Staged on open ground, 96 engine failures at 3 to 25 m and up to 19 m/s: before, every aircraft was lost, now 83 come down with the crew alive. At the normal height of 7.6 m all 24 do, at 25 m 14 of 24. The height at which a hover becomes deadly is the point of the published height and speed limits, not checked against one aircraft's chart. A crew that is dead or a hull that is shot through still falls. Bushes, slopes, craters and men under the rotor don't wreck a hull that comes down there. Set by eye: a rotor that touches a wall or a tree, or a hull that comes down on something solid, is lost.
* **Coming to rest.** `Laws.Topple` lets a hull that strikes on one edge turn about it, from the closing speed and then gravity. Past the balance point, atan of half its width over the height of its centre, it goes onto its side. It gives back a tenth of the speed, inside the [.03–.2 of frontal barrier tests](https://jsheld.com/uploads/Vehicle-Frontal-Crush-Stiffness-Coefficients-Trends.pdf). The place and speed come from free fall, and the moment from the lowest point of the airframe in its attitude (`Laws.Lowest`, asked by the rules and the picture): a dive ends when the nose touches, up to a third of a second before the middle would. The tanks burst when the whole hull is down (`Laws.Tips`), and the paint burns only as far from the fire as `Laws.Kindles` reaches, about 5 m.
* **Folded gear.** Landing gear has to take 1.5 times an 8 inch drop ([14 CFR 29.725](https://www.law.cornell.edu/cfr/text/14/29.725), [29.727](https://www.law.cornell.edu/cfr/text/14/29.727)), which is 2.45 m/s (`Laws.GearLimit`). Above that the gear folds outwards and the hull lies on its belly, whose height is the `HitHull` marker of the model. A fall from low flight ends at about 18 m/s. The angle the legs fold to is set by eye.
* **Sliding out.** The ground stops the sink with an impulse and holds on with friction meanwhile, so `Laws.Skid` takes grip times the sink rate off the ground speed. The rest runs out by the same grip, soil friction without cohesion. [NASA's CH-46 on soil](https://ntrs.nasa.gov/api/citations/20150001249/downloads/20150001249.pdf), 33 ft/s forward and 25 ft/s down, came to rest 8 ft on. The law gives 6.4 ft on field soil. Our aircraft slide 0.6 to 6 m. `Skirmish.SlideOut` settles the resting place in the tick of the impact, ends it at houses, hulls and men, and no rule runs anybody over. The same impulse stops any turn, which is why the wreck doesn't turn on.
* **Snapped blades.** A main blade hangs on a hinge. Struck at its tip it swings about that hinge, and its own inertia bends it by x − x³ along its length, most at 1/√3, 58% of the way out (`Laws.BladeBreak`). There it snaps. The inner end stays on the hub. The tip of the outer end stops dead, which takes a quarter of the tip speed from its middle and turns it the other way round (`Laws.BladeThrow`): a Black Hawk's 3.2 m end leaves at 122 m/s. In the air a flat plate's drag of 1.2 slows it over `Laws.BladeReach`, about 3.6 rotor radii, and on the ground the grip of a field. Checked against a rollover on an apron, where the rotor struck the ground at a standstill ([AAIB, G-CLPR](https://assets.publishing.service.gov.uk/media/5422eaafed915d1371000019/Robinson_R44_Clipper_II__G-CLPR_10-09.pdf)): one blade broke a third of the way out, a man was hurt about 60 m away and a piece lay 300 m off. So the long throw is real, and breaks also happen nearer the hub than this law puts them. An aircraft that rolls onto its side stands its rotor on edge, with the hub half a hull's width off the ground. Its blades then snap at that length, because what is longer strikes the ground. A picture only, nobody is hurt by one.
* **Falling on things.** `Battlefield.Crush` breaks what lies under the fallen hull and would give way to a tank: fences, hedges, the low run of a garden wall, sandbags. The high part of a wall and grown trees stay. An aircraft shot down by a shell or missile burns from the hit on, as a vehicle with the same damage does. The burnt patch starts under the tanks at the place of rest, as wide as the hull, and spreads like that of any other wreck.
* **Transport hops.** ADS-33E table VI gives 6°/s and 15° for limited agility in hover and landing. Section 3.11.1 starts a hover capture at 6–10 kt. Section 3.11.7 tests departure and abort over 800 ft at 40–50 kt and about 20° pitch. For normal transports `Laws.Departure` takes the greater of leg length / 800 ft and (initial speed − 10 kt) / (40 kt − 10 kt), clamped to [0,1]. `Laws.FlightLimits` interpolates pitch rate from 6 to 13°/s and thrust tilt from 15° to the 30° bank limit, which a transport breaking away from fire already used. The test asks for less because it is a routine flight. A crew bringing a squad into a battle flares as hard as it may. These handling tests are proxies. The blend and caps are game choices. Keep the fraction fixed from the order or automatic recall through the flare. Recomputing it as speed fell delayed settling by 10.25 s over 300 m. Word to unload on the way to the same place does not start a new leg.
* **Stopping on the spot.** `Laws.StopWithin` finds the plateau deceleration that covers the distance left, between half the limit and the limit. The last ramp back to level covers `d = r t³/6` from `v = r t²/2`, so it needs `2v²/3d`. The smaller of the two holds. `Laws.FlightTilt` leans along the change of speed asked for, at the rate pitch and roll can follow together. The disc keeps its lean in space while the hull yaws under it.
* **Arrival with a squad.** `Aviation.Broadside` turns the hull across its approach during the flare, the nose to the side home is on. Over a flat roof it takes the line of the ropes there. `RoofUnder` knows that roof by the place it hovers at, whichever way the nose points. Where something tall next door keeps the rotor too high for the ropes on that side (`RoofReach`), it stands on the other side of the roof. If they reach from neither, the squad gets out beside the house and goes in by the door. Both are game choices. It never turns for a place on a helipad or when the player gave a direction. The word to unload goes out while it brakes, the climb to rope height falls into the flare and the doors are open when it stands.
* **Turnaround.** The squad leaves its cover once the aircraft needs less time to set down (`SettingDown`) than twice what they need to walk there, and stands 4 m outside the disc its pilot wants clear, up to 45° round towards the door (`StepUp`). Under fire it waits for the hover height and runs. The doors start open so that they are open at touchdown (`AtTheDoors`, `Laws.Descent`). Empty, it flies home (`FlyHome`). The factor two, the 4 m and the 45° are set by eye, owner helicopters. Nobody is told to look anywhere: each man faces away from the middle of his squad (`AssignWatch`).
* **Flight comparison.** [UH-60A steady trim, figure B1(d)](https://ntrs.nasa.gov/api/citations/19870008283/downloads/19870008283.pdf#page=30) shows a few degrees nose up near hover and roughly level at 50–100 kt. Our zero represents balanced thrust and omits fuselage trim. In the [NASA/Army dash and quick stop, §5.3.3, figure 47(a)](https://ntrs.nasa.gov/api/citations/19940011320/downloads/19940011320.pdf#page=30) the pilot reversed from about −15° to +25° at 55 kt. We have no verified UH-60M routine takeoff or approach attitude limits. In the Red Salt replay a Black Hawk leaves the pad for a point 38 m ahead, then takes a new order 2.5 s later for a point 24 m forward and 12 m across from the pad. Over film seconds 20–26 the simulated range changed from −23.3°…+23.2° at up to 13°/s and 16.3 kt to −14.5°…+8.1° at up to 7.1°/s and 11.8 kt. The cut ends during the flare.
* **Flare.** For speed v and signed acceleration a along the velocity, use the slower pitch ramp j. At the level attitude t = a/j, the shifted speed u = v + at/2. The symmetric flare then peaks at b = min(√(uj), g tan(tilt limit)). `Laws.BrakeDistance` uses t(v + at/3) + u(u/b + b/j)/2 for braking and obstacle lookahead. Unwinding at rate j consumes a²/(2j) of the remaining velocity change plus half a time step of acceleration in the discrete update. Settle only within one braking step, with speed at most g tan(30°) Δt and enough time to level in that tick. On straight trips from the Red Salt pad to a settled hover, an empty Black Hawk took 15.25 s over 38 m, 25.60 s over 300 m and 41.35 s over 600 m, previously 13.20, 25.00 and 40.60 s. Cruise speed stayed at 18.78 m/s.
* **Climb and clearance.** As a gameplay choice, use the same normal acceleration limit a = g tan(30°) vertically. This is a control limit, not a measured aircraft maximum. `Laws.VerticalRate` closes the height error with the same discrete braking calculation as pitch and roll, limited by spare power on ascent and 300 ft/min on descent when power permits. For a rise h ahead, `Laws.ClimbTime` uses a symmetric climb from rest to rest. Its peak rate u = min(√(ah), spare power / weight) gives time h/u + u/a. Limit forward speed to distance divided by that time and deduct climb power mg × vertical speed before accelerating. A 400 m Apache run on level, 2% and 10% grades held 18.91 m/s across the middle 200 m in each case. Peak vertical acceleration fell from 286.22 to 5.66 m/s² on the level takeoff.
* **The way before the click.** `Skirmish.FlightPath` draws the straight way to the goal one rotor radius at a time. Its height is the pilot's own: `RotorClearance` of everything within his braking distance ahead (`Laws.BrakeDistance` at full speed), and down again at no more than `Laws.Descent`, 300 ft/min. A stretch is red where `Skirmish.ReportedFire`, the law of the sight lines, finds a reported weapon that can hit an aircraft there. It knows nothing the side hasn't been told. Checked against 46 real flights of 150 to 1,130 m on Foundry and Red Salt with four guns and missile teams beside the way: the flown height differs by 1.5 and 0.6 m on average, up to 40 m on the climb to a tall roof, where the pilot starts later. At 95 % of 3,426 points the red matches what the gunners really saw and could reach. What it misses is mostly an IFV gunner more than 200 m away, who sees further than the reported law assumes, or a gun whose report lapsed during the flight.
* **The way home.** A pilot who goes home by himself, for fuel, ammunition or an engine, and the computer's pilots on every flight to a pad, read once a second what their side has reported against the rest of the way (`Aviation.ChooseWay`). The danger is the preview's: `Aviation.InReach`, asked along the way by `Aviation.Survey`. If the straight way is covered, `FindWay` looks for the shortest over squares two rotor radii wide, where a covered metre counts twenty and one next to it two; both weights are by eye, the first only has to be large. The height asked for is that of the highest thing within the braking distance, so a way behind a ridge or a row of houses counts as hidden when it is. He turns for the next corner where he would have to brake for this one. If every way or the pad itself is covered, he comes down on the nearest clear ground outside it and goes on when a way opens. An order from the player to a pad is flown straight. 64 starts with a reported launcher or gun near the way: 29 lost and 35 home after 37 s before, none lost, 44 home after 64 s and 20 waiting after. If nobody has reported it, he flies into it as before: 28 lost either way. A search takes 1 to 2 ms.
* **Lifting off and coming in.** `Aviation.Fly` lets a helicopter move off as soon as it is `Laws.HoverHeight` (10 ft, the top of the usual hover in the FAA's FAA-H-8083-21B) above everything under its rotor and climbs on to its height while it gathers speed. What rises ahead slows it only as far as it needs the time to be that hover height above it. To a landing it comes down along `Laws.ApproachSlope`, 10 degrees, the middle of the 7 to 12 of a normal approach in the same book, clear of what still lies below, sinks on without a stop once it is within two metres and at rest by then (`Laws.RestTime`, twice the settling time, measured on landings), and touches down at `Laws.Descent`. Its wheels stay 40 cm up, by eye, while it still drifts. 48 earlier paired flights on two maps: over the place at 8.4 m instead of 12.6, down 5.5 s later instead of 8.8, away 1.1 s sooner, never less than 1.8 m above anything (0.9 before).
* **Breaking off a landing.** A pilot who sees a guided launch breaks away on the way in as well (`Aviation.BreakAway`) and then flies the landing again. If he would stand on the ground (`SettingDown`) before he could be one rotor radius aside (`Laws.Sidestep`), he sets down. In the air he looks for a place where something solid hides the whole aircraft from the launcher when the missile arrives (`Hidden`: `Battlefield.ClearViewAt`, the sight everybody uses), within what his speed, a full bank (`Laws.Swerve`) and a dive with the collective down (`Laws.DiveRate`) can reach by then. Without one he breaks across the line of sight as before, low. While he breaks away he climbs for something in his way only when he has to. 256 starts with a launcher by the pad: 67 crews broke away, 21 towards cover, 18 of those were out of the launcher's sight when the missile came. 65 were lost instead of 67: it takes 1 to 4 s, and from close up it sees past what hides him from the ground. Holding its last aim while its own view is blocked changed none of the 256.
* **Fire from the ground.** Everybody who can raise his weapon fires at a helicopter within its own reach: rifles, machine guns, and a vehicle's roof and coaxial guns as high as the mount elevates (`MountSpec.CanEngage`). Volume is the point: [FM 44-18, appendix D](https://www.globalsecurity.org/military/library/policy/army/fm/44-18/Appd.htm) calls it the best protection small arms give, and [FM 23-14](https://www.globalsecurity.org/military/library/policy/army/fm/23-14/fm231_11.htm) has the whole unit lead the aircraft. There is no special chance to hit. Range, movement and spread give it, as against anything else. A tank's main gun isn't used.
* **Below a gunship.** A squad most of which stands in its view with nothing that reaches it, and a crew it can hurt, get out of its sight by the rule they have against a tank (`Skirmish.HideFromArmour`, `Skirmish.Endangers`), behind their own smoke, and go on when it has left. A place counts as hidden from the height at which it flies.
* **A pilot under fire.** Rounds that hit him, or suppress him, make him break off behind the nearest thing that hides the whole aircraft from whoever fired, within what he can fly in 2, 4 or 8 s (`Aviation.MindFire`, `Hidden`). With a squad to set down he breaks off once for an order and then sees it through. Best is a place where nobody else he knows of has him either (`Shelter`, with the reach in `Sighting.SkyReach`). If somebody has a clear view of him where he hid, he moves on. When one more hit would cost him an engine (`Laws.NextHitCrippling`, half the hull) he flies home, also in the middle of breaking off, is mended on the pad and takes up his order again. The computer asks the same function before it sends him out.
* **Flares.** Every helicopter throws them by itself at an air defence missile. Half a second after the launch when one of the crew sees the launcher, 1.5 s when only a comrade does and has to call it, never when nobody does (`Aviation.Warn`). Both times are set by eye. A burst is six flares, thirty aboard, so five missiles (`VehicleCrew.FlareLoad`), refilled on the pad for a store a flare. The pilot banks across the missile's way without slowing down and hides from where its last third begins. After two thirds of its flight it commits: `LauncherSpec.Fooled` × how far he has flown from his flares (nothing within one aircraft length, all of it from two) is the chance that it goes for a flare. **`Fooled` = .7 is a game choice, not a published figure**: set once from 36 battles each at .65, .75, .8 and .85, so that a careful pilot loses about 5 of 12 aircraft. Launch, reliability and damage are unchanged. Guns, cannon and wire- or laser-guided missiles don't care about flares.
* **A missile that goes for a flare** keeps its place, its speed and its direction, with the sideways speed it had from following the aircraft, and turns onto the one circle that leads through the flare: 2 × sin(angle to it) ÷ (distance to it) radians a metre, reached over four ticks (by eye). Then it flies straight on (`ShotSystem.AdvanceFlight`, `Flight.course`, `pace`). This only shapes the miss: whether it misses is drawn before.
* **A flare in the air.** Thrown at 30 m/s, 16° upward so that it stays under the rotor, with the aircraft's own speed added, .1 s apart to both sides. Drag in proportion to speed gives it a sink of 8 m/s (`Decoys.At`, exact solution). It burns for 4 s. The missile has its own point one aircraft length to the side (`ThrowFlares`); the burst is only drawn. The picture (`FieldEffects.DrawDecoys`) is set by eye: a white core .35 m wide or four pixels, whichever is more, a rim of yellow flame, a missile's trail of smoke in white that hangs for about six seconds, and one light for each side of the burst with the hand flare's candela for each flare, which reaches as far as a fire's does (half a percent of the light on the field) and not only as far as the hand flare's pool on level ground. It goes out in water.
* **A missile needs to see its aircraft.** An air defence missile keeps homing only while nothing solid stands between its nose and the aircraft (`ClearViewAt`). Behind a house or a hill it flies on to where it last aimed.
* **Where the computer's gunship works from.** `Commander.AirStation` compares his place with five at his weapon's reach by who among the known enemies could fire on him there (`GunsOn`): the sum of (reach ÷ distance)² of every rifle and roof gun with a clear view, which is how large he looks to them. Within reach and sight of a known missile team or IFV he takes no place at all. After a missile he goes home for new flares and then comes back. He leaves his place only for one with half that risk; the half is set by eye, so that he doesn't move for nothing.
* **What air defence is worth to the computer.** `Commander.SkyWork` = men and vehicles at risk × gunships known and transports in the air × (1 − c r)^n, where n counts its missile teams, and its IFVs by the area their cannon reaches against a missile's, r the launcher's reliability and c the share of its towns that one post covers. Each team is worth less than the one before and never nothing. Before the first reported flight it is nothing: teams bought on suspicion made the attack on a passive company late in 5 of 128 battles. A team goes to whoever of ours is nearest to the gunship, or to where it was last seen, by truck when one is free. Before that the first stands with the attack and the others over a town each.
* **What a gunship is worth to the computer.** Work = support for the advance × (1 + enemy vehicles that fight with a gun and that somebody reported and nobody reported lost, at most one for each squad of the advance), over the seconds until its stores have come (`Commander.Prey`, `PurchaseBid`). A missile gunship counts only armour. A reported enemy tank adds what a second tank would be worth against it, because its missiles open the same way. It bids like a tank and saves up like for a tank. Without a pad the bid carries the pad's price too, and the pad is built as soon as its own stores are there. It has one at a time.
* **An answer before the wish.** In Town Control a gun vehicle at one of the computer's towns comes before whatever it still saves for, when nothing it has answers it and something that does can be paid for at once. A fit tank, gunship or raid team that would still find it there answers it (`Commander.GoesAfter`, `There`). So does a launcher squad with it in its sights, but only until it has stood there longer than the new unit takes to come. Of what can be paid for, the highest of the ordinary bids wins. If what it saves for would stand before that vehicle sooner, it saves on: seconds until its price is in, to build, and to walk, drive or fly there (`Reaches` in `Purchases.cs`). Then it goes on saving.
* **Looking over cover.** An attack helicopter that stays low and waits on station at its hover rises for a reported enemy it can hit but can't see (`Skirmish.UnmaskedBy`): the least height with a clear line (`ClearViewAt`), plus its own eye height so the hull looks over the edge, and never above 25 ft over the highest thing between them. It climbs with the power it has. At the top it waits as long as a report counts as news (`Laws.RiseTicks`), 4.25 s, or until its burst is done and its missile has landed, then goes down at `Laws.Descent`. It stays down when its fire is held, when anybody it can hit is already in sight, when the report will be stale on arrival (`Laws.ReportChance`), when he has already looked there since the report and seen nobody, and when another reported weapon or a missile team would reach it up there (`Skirmish.ReportedFire`). A target the player ordered overrides the last reason. Enemies at windows are left out. The way before the click ends with this rise. Staged on Foundry and Red Salt with one reported tank or squad behind cover, 25 of 64 rose, 7 to 13 m on average for each kind of target, and every one fired and went back down.
* **A missile team's sky.** Holding the sight key with a missile team shows where a helicopter at its lowest safe height is inside the launcher's reach and the gunner's sight (`Look.Preview`), instead of where a man on the ground is seen. Against what the gunner really sees on both maps, 1,493 of 1,494 places agree.
* **Shared approach.** `RotorRoom` takes the larger of half the turning length and the rotor radius plus horizontal mast offset. The pilot on station keeps the spot. Friendly pilots otherwise compare order time and range, keeping the waiting rotor outside the leader’s field landing circle. Only actual positions can block a flight from another army. This approximates arrivals, with no general en-route air traffic planner.
* **Reserve and diversion.** [14 CFR 91.151(b)](https://www.law.cornell.edu/cfr/text/14/91.151) requires a 20-minute reserve at normal cruise for a VFR rotorcraft flight. As a game rule, `Laws.ReturnFuel` uses the burn at 40 kt and mission mass times 1,200 seconds plus the time to the nearest open pad at the vehicle’s speed. A serviceable destination takes priority over any nearer pad. If none is clear at reserve, test the current location, then rings spaced by the rotor radius against the field landing rule. This finds the nearest sampled site, with no wind correction. Without ammunition but with fuel left, start those rings at the nearest pad, or at the yard when there is none. A gunship leaves a pad only full, or with some ammunition and the reserve for the way to its post and back.
* **Circle.** A helicopter told to circle flies as wide as its gun still reaches the middle from all round: gun range less its own length (`Aviation.CircleRadius`). Without a gun, or with missiles only, it is the radius it turns at full speed at `Laws.CombatTurn`. Its speed is what an ordinary bank holds there, √(`Laws.NormalAcceleration` × radius), never above its cruising speed. From outside it comes in along the tangent (`OnCircle`). It circles until another order comes, and once round, 360°, when another stop waits.
* **Lean in a turn.** Turning on the spot, the disc keeps its lean in space while the hull comes round under it. In a banked turn the lean comes round with the machine. Kept in space there too, a turn of ω at a sideways pull a pulled the machine forward by a × ω more every second, faster than a transport's slow pitch could take back, and a Black Hawk on a circle sped up without end.
* **What an order will cost.** `Aviation.Foresee` answers before the click: seconds until it is there, share of the tank left then, seconds it can stay after that, where and why it would turn back, what it waits for, and the first reported weapon that reaches the way, with how many. It flies the order through with the pilot's own steps, twenty a second (`Aviation.Advance` on a copy of the motion, `FlightMotion`): the word on its way by radio (`Radio.OrderTicks`), what he does until he hears it, weather that keeps him on the ground, every stop before this one, the squad's walk to the door ring and its getting in (`Group.BoardTicks`), climb, turn, leg, flare and touchdown. The fuel is that of each step from `Laws.Flight`, the turning back is the pilot's own rule (`Recall`). Only reported enemies count. The squad's walk is taken as a straight line. 18 flights for each of 12 orders on three maps: every one within 2 s or a tenth, a quarter of a second off in the middle for a landing. Before, 23 of the 162 for the same nine first orders were.
* **A stop on the way.** With another order behind it a plain stop is flown past. The pilot turns off r·tan(θ/2) before it, r = v²/a being the bend at the bank of an ordinary turn, but no sooner than he would begin to brake for it (`Aviation.Onward`). That is the fly-by turn of instrument procedures.
* **The nearest clear spot.** `Aviation.FieldSpot` goes through the whole metres round the click, nearest first, and takes the first where the landing itself is allowed. `Map.FieldPlaces` leaves out what any landing circle can't have, one rule for each square metre (`Unfit`). In 24 places in three towns a search on every metre and 5 degrees found none nearer. Where no such place lies within two fronts of a line squad, they go down on ropes.
* **Powered standby.** A crewed, fuelled helicopter on the pad shows governed rpm at flat pitch with zero coning and ground wash. A stopped rotor settles to the model’s blade droop, and one that gets its power back runs up as fast as it ran down (`Rotorcraft.Spin`, about 2 s). This display convention reflects immediate takeoff in the rules. It consumes no extra fuel or supplies.
* **Rotor exposure.** One number: a camera in daylight holds its shutter open for `Laws.Shutter` = 1/250 s. That is what [Fujifilm advises for aircraft with rotors](https://www.fujifilm-x.com/en-gb/learning-centre/freezing-movement/), so that the machine is sharp and the blades blur a little; above 1/1000 s they [stand still](https://www.nikonusa.com/learn-and-explore/c/tips-and-techniques/capturing-or-freezing-motion-in-photos). A 180° shutter at 30 pictures/s (1/60 s) covered 14% at the tip, and the machine looked as if its rotor had been taken off. The same number holds at night. `Laws.BladeSweep` is the angle a blade turns in that time, or in the whole picture when that is shorter. `Laws.BladeCoverage` gives the fraction of the exposure occupied by a blade at radius `r`, capped at one, from mean chord divided by arc length. The main chord is solidity × disc area / (total blades across all discs × radius). At 284 rpm an Apache blade sweeps 6.8° and covers 61% at the tip, and all of it up to 61% of the radius. The main sweep is centred on each visible flap pin. `VehicleLayout` measures the spindle width across the first blade mesh at the pin, allowing the same 1 mm joint tolerance as the aircraft export check. We approximate the taper from there to the mean chord at 20% radius. When tip travel falls to one mean chord per exposure, at about 60% of full speed, the solid blades take over at the same pins, where the blur's middle is as wide and as dark as they are. The Apache and Black Hawk tails use the mesh dimensions, 55 and 66 in radii and 187 and 245 mm representative chords. The Apache tail chord is an art approximation. The [Apache tail spacing](https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/31) uses alternating 55° and 125° gaps. The [Black Hawk](https://vertipedia.vtol.org/aircraft/getAircraft/aircraftID/68) has equally spaced blades on a canted shaft. The finite blade width `c/r` and shutter travel `ωt` give a trapezoidal exposure profile. The flat part spans `|ωt − c/r|`, with a linear fade on either side over the smaller angle. A fan that covers a full turn collectively has no edge between sectors. The blur hides the area of the blades it stands for within 4%, whatever the exposure. The paint is dark, 0.9 to 1% of the light on level ground at that hour as the picture draws it; the share is set by eye.
* **Rotor on film.** Blades look alike, so a picture taken after more than half a gap between two blades shows them turning backwards, and after a whole gap standing still. `RotorRig.Update` therefore turns them at most 0.236 of a gap per picture, the golden ratio's third power, so that they never keep returning to the same places. A Black Hawk passes 0.29 gaps in 1/60 s: its rotor is shown at 82% of its speed at 60 pictures/s, at full speed at 120 and at 41% at 30. At 2x and 4x it turns no faster on screen. Sound and flight use the true speed.
* **Rotor shade.** The solid blades stay in the scene while they turn and draw only their shadow, by the same sun, shadow map and strength as the hull's. So it turns with the picture and falls on ground, roofs, vehicles and the machine itself, and does not darken what is in shade already. It has no blur of its own from the shutter: at the tip of a Black Hawk it is one chord wide at full strength where the blade's picture is 1.5 chords wide at 66%.
* **Rotor sound.** At 200 ft, [Fort Carson table 5-3](https://home.army.mil/carson/1016/4934/5669/noise-management-2018.pdf#page=56) gives maximum flyover levels of 90 dBA for the AH-64, 86 for the UH-60 and 87 for the UH-72. [DoD table 1](https://beyer.house.gov/uploadedfiles/final_report_-_helo_noise_withlettersv2.pdf#page=17) gives 91 dBA for the UH-1. Add `Laws.FreeFieldLoss` at 60.96 m to obtain the equivalent one-metre source. At 500 ft this predicts 82, 78 and 83 dBA for the Apache, Black Hawk and Huey, compared with 82, 77 and 83 in the tables. Use the light UH-72 as a proxy for the Gazelle and the American attack and transport classes for their Russian and Chinese peers. One flyover level stands in for all powered flight. `Skirmish.Aviation.Audible` samples the rotor joint, tests enemy sound with `HeardBy` and returns position, blade beat and source level to the mixer. The mixer adds no sighting.
* **Rotor in the mix.** `FieldAudio.BladeGain` keeps two thirds of the real difference in decibels to a tank, because `RangeGain` takes 4 dB for each doubling of the distance where open air takes 6. A source heard twice as far away outdoors is then heard twice as far away here. The tank is the anchor: a moving M1A1 gives 89 dBA at 50 ft in the [BAX and CACTF impact statement, chapter 4](https://home.army.mil/wainwright/3815/0948/6397/09_Final_EIS-BAX-Chap04.pdf) (read in the search engine's excerpt, the file itself could not be opened), and at full load its layers add up to 0.85 times its volume, measured on the finished mix. On the ground with flat blades a powered rotor loses 17.8 dB, the difference between zero-pitch idle at 70.2 dBA and a hover out of ground effect at 88.0 dBA for the AH-64 at 100 m in [ADA191059, table B2](https://archive.org/details/DTIC_ADA191059). Without power `Rotorcraft.Spin` slows picture and sound together. Pitch follows the speed and level its sixth power, as [NASA TN D-7623](https://ntrs.nasa.gov/citations/19740025321) found for broadband rotor noise. By ear: the change between flying and flat blades runs at 12 dB a second.
* **Rotor recordings.** Two filmed rotors carry all eight aircraft, a two-bladed Huey at 10.8 and a four-bladed Apache at 19 blade passages a second. An aircraft plays the one nearer to its own beat on a musical scale, at the speed that gives exactly that beat. `Art/sounds.py` holds the colour of the recording still and strings runs of 6 to 11 passages together for 11.1 and 15.4 s, so nothing comes round within ten seconds, not even in the Z-10 at 27 beats. The tank's turbine under load is a 14 s stretch at one speed. Its tones stay within 0.2%.
* **Helicopter engines.** Four filmed aircraft, each made into 14 s at one speed the same way: a [Black Hawk on its pad](https://www.dvidshub.net/video/843178) for the T700 aircraft and the Z-10, a [Mi-8 hovering](https://www.dvidshub.net/video/815108) for the Mi-8, the Ka-52 with the same family of engine and the Z-8L, a [Gazelle overhead](https://www.dvidshub.net/video/694412) and a [UH-1N overhead](https://www.dvidshub.net/video/1020581) for the Huey, whose single engine nobody filmed as closely. The Gazelle's whistle checks the data: 13 blades at 5,912 rpm in `Laws.Flight.cs` pass 1,281 times a second, the film has 1,292 Hz. The blades of the Mi-8 and the Black Hawk pass 16.2 and 17.2 times a second on film, 16.0 and 17.2 in the data. The governor holds the speed, so pad and flight share one recording at its own pitch. It starts at 200 Hz, because the thump below belongs to the blades. The 70.2 dBA of the Apache on the ground are turbine and flat blades together, and nobody measured them apart: each gets half the power (`FieldAudio.FlatDb`). The turbine keeps its half in the air. So you hear it whine beside the pad, and under the blades once they pull.
* **Wash.** Far wake is `2 vi`. `Laws.WashAt` uses the measured peak near 1.6 rotor radii at a hub height of 1.14 radii, about 1.8 times inflow in [NASA T613 figs. 12–13](https://ntrs.nasa.gov/api/citations/20160006428/downloads/20160006428.pdf#page=8). The rise to the peak and inverse radial decay are approximations. [Ramasamy, Potsdam and Yamauchi, fig. 32](https://ntrs.nasa.gov/api/citations/20190001362/downloads/20190001362.pdf#page=25) compare peak outwash at 1.156R and 2R. Averaging approximate readings in four directions gives a speed ratio near 0.92. We use this tandem-rotor result as a proxy for all types. Between 1.14R and 6R multiply speed by `(1.14R/h)^0.15`, which gives 0.92 at 2R and 0.88 at 2.6R. Above 2R this is extrapolation. [Figures 9–10 and pp. 10–11](https://ntrs.nasa.gov/api/citations/20190001362/downloads/20190001362.pdf#page=10) show an isolated rotor wake becoming uniform at three diameters. Beyond that point we assume inverse-distance jet decay from the speed at 6R.
* **Dust from a rotor.** The view uses the posed hub and the last loaded wake speed times the fraction of governed rpm. `Laws.WashCentre` trails the hub by ground velocity × hub height / wake speed. Treat the radial speed as a neutral wind at 0.30 m, a representative sampling height for the wall jet. At the same height `Soil.DustFlux` uses friction speed u = 0.4 V / ln(0.30/z₀). For disturbed dunes, worked fields and beaten desert ground use (z₀ in metres, threshold t in m/s) of (0.00007, 0.32), (0.00031, 0.55) and (0.00133, 0.51) from [WRAP tables 8-3 and 8-5](https://default.sfplanning.org/temp/Air%20Quality%20For%20EP%20and%20Consultants/Air%20Quality%20References/WRAP%202006.pdf#page=140). Above t the vertical flux is 2.61 ρ/g × (u−t)(u+t)² × 0.0001 per metre, in kg/m²/s. The last factor uses the low-clay limit of [Marticorena and Bergametti eqs. 27 and 47](https://www.eskom.co.za/wp-content/uploads/2026/10/55.-marticorena-bergametti-1995.pdf#page=10), converting cm⁻¹ to m⁻¹. This adapts wind erosion to a transient wake. No soil moisture or clay survey exists. `Skirmish.WashLifts` excludes hard surfaces, reported pads, buildings, meadow and submerged ground. At a 60 ft sill height the Black Hawk's peak stays near 13.1 m from the hub axis. `FieldEffects.Downwash` samples ground flux between 1.1 and 2.1 rotor radii in eleven directions, each for itself. A wave starts every 1.4 s where the wake meets loose ground: one bank of dust per direction, from 0.6 to 0.9 radii outwards. The banks move at half the wash speed. Beyond the peak that speed falls as one over the distance, so the way out is √(r₀² + 2k·4 s·(1 − e^(−t/4 s))) with k = half the speed at 2R times 2R; the front of a Black Hawk's cloud starts at the 35 to 45 ft/s [measured at Yuma](https://ntrs.nasa.gov/citations/20110011703). A house in that direction ends the way. Dust that goes round again fills the disc within about 5 s and clears as fast; that time, the size and the density of a bank are set by eye against [a Black Hawk in its own dust](https://www.dvidshub.net/image/9226938). This affects the picture alone.
* **Plants under a rotor.** The grass and bushes a side sees under a low rotor lie outward from `Laws.WashCentre` with `Laws.WashAt` at each root: flat from 13.9 m/s, not at all under 5 m/s, where the far jet is lost in the weather's own gusts. Slow waves 16 m long run outward and take up to three tenths off the lay. The lay builds and dies down over about a second, so that nothing jumps at touchdown or take-off, and a wreck raises none. The two limits for plants, that second and the waves are set by eye. A hovering Black Hawk lays them from about 3 to 58 m from the hub axis. This affects the picture alone.
* **A new course.** The pull goes straight for the velocity it wants, towards the goal at √(2·a·distance), so a sideways order bends the path instead of stopping it first. Only the part of that pull that adds speed takes engine power; a bank turns for nothing. It looks for roofs along the old way as well while it turns. Drift comes off at 4v/T, with T = 3d/v (`Laws.DriftPull` in `Laws.StopAt`, minimum-effort guidance to a place and a velocity), and has its share of the bank first; braking gets the rest and is planned with nine tenths of it (`Laws.BrakePlan`, by eye), so that no approach runs past its place. The last metres after a crooked approach follow `Laws.Settle`, a spring and damper whose time grows with the way, speed and pull left over the tilt's ramp; its damping of 1.5 is set by eye for the quickest rest. 216 orders at random over two towns: 23 stops in the air, 97 before.
* **Holding a hover.** `Laws.HoverDrift` moves the drawn hull about the place the rules keep it at, two slow waves per axis, inside the precise hover of ADS-33E-PRF: 3 ft along and across, 2 ft up and down, 5° of heading. Each push back is a tilt by `Laws.Bank`. It fades in over 3 m of height and out by 10 kt. The periods, 5 to 13 s, are set by eye against [a Black Hawk with men on the rope](https://www.dvidshub.net/video/491070). The top of a rope goes with the hull, its foot stays.
* **Off the ropes.** Each file runs to its own half of a ring first, 2 m beyond the rotor tips, and to nearer places where that ground is taken. Sent no further than that ring (`Skirmish.RopeRing`), they stay on it. The 2 m are set by eye.
* **People under a low rotor.** Where `Laws.WashAt` reaches Beaufort 7, 13.9 m/s, the [force at which walking against the wind is an effort](https://weather.metoffice.gov.uk/guides/coast-and-sea/beaufort-scale), `Helicopters.Blow` makes whoever is on his way run and whoever waits kneel with his back to the rotor. Inside the ring of the strongest wind counts as that ring. Someone who fights, works, watches an arc or has an ordered posture carries on.
* **Fast ropes.** [Transport](../Assets/Scripts/Simulation/Transport.cs) reserves a clear path from each door to an open place on the ground. The sill hovers at 40 ft, the height the [101st Airborne’s rope SOP](https://home.army.mil/campbell/download_file/view/20c0cc59-3a74-44e6-b77a-9dfc0217e7f4/782) recommends for its drops (read in a search excerpt, the file itself did not open). [TC 21-24’s qualification height](https://www.militarynewbie.com/manuals/pdfs/TC-21-24-Rappelling.pdf#page=72) of 60 ft was used before. Check the full height from the beam plus [15 ft on the ground against the 90 ft training limit](https://www.militarynewbie.com/manuals/pdfs/TC-21-24-Rappelling.pdf#page=97). The line is [1.75 in thick](https://www.novabraid.com/rope/fast-rope/). To keep one rope visible even when several riders share it, draw the line at their grip once. For diameter d and pixel width p in metres, the fraction of a pixel covered is min(1, d/p) across the central |d − p|, falling linearly to zero across a total width of d + p. The crew and door heights and the rope spacing come from each model’s seat, sill and beam joints. Apply the US training limits as proxies on the other transports. Each beam admits another rider after [one second](https://www.militarynewbie.com/manuals/pdfs/TC-21-24-Rappelling.pdf#page=90) if the ground is clear and the [1,500 lb attachment limit](https://www.militarynewbie.com/manuals/pdfs/TC-21-24-Rappelling.pdf#page=97) permits it. At 290 lb that allows five per line. A move stops new descents and waits for everyone on a line to touch down.
* **Rope off a roof.** `Skirmish.RopeDown` takes a man off a flat deck without an aircraft. He climbs the 0.86 m parapet (`ShotPath.FlatParapet`) in the time and arc of any other stone wall, then follows the descent law below from the deck to the ground. Spacing and the 1,500 lb limit are the same as on an aircraft's beam; holding a wall anchor to the same limit is an assumption. The next man waits for somebody standing at the foot, not for a casualty lying there. A man who is hit falls by the same rule. `BuildingChecks.RoofRope` measured six men down from two storeys within 10.4 s.
* **Room for the ropes.** `RopeRoom` is the one test for a drop on open ground: both rope feet on free ground, a rope long enough from the hover height there (`Aviation.RopeLevel`), and a clear walk to a free place for everybody aboard. The order, the arrow and the planner ask it about the ground alone; on arrival it counts whoever is there. The search for another spot goes out by one rotor radius at a time up to `LocalReach`.
* **Drop on a held roof.** `Lower` sends the next pair only while the deck has room for them, counting the men already on the ropes. While the fight for the stairs is open the aircraft holds its hover with no time limit of its own; low fuel or a lost engine ends it through the usual recall. Before a fight has begun the 10 s door wait applies. If the fight is lost, whoever is still aboard stays aboard.
* **Descent time.** Use 12.5 ft/s, the midpoint of the [reported controlled range](https://pmc.ncbi.nlm.nih.gov/articles/PMC12875842/). `Laws.RopeTicks` rounds `drop / speed + speed / g` up to whole ticks. Equal acceleration and braking ramps are a game approximation. `RopeProgress` positions the body, the hit target and the hands on the same clock. A level 40 ft drop takes 72 ticks or 3.6 seconds. If a rider loses hold, carry his last downward speed into free fall under the shared gravity. Update height by v Δt + g Δt²/2. Bleeding continues. On impact, mobile riders go through the existing severe wound rule and incapacitated riders retain the original wound. There is no height-specific injury rule yet. A blocked landing ends the unload once after the usual 200-tick door wait. Only grounded men can capture, guard a pickup or give and receive aid.
* **Roof landing.** Airborne Unload over a terrace aligns the two beams with the roof's stair approach. The same hover height and descent clock start at deck level. A free indoor post is reserved per rider before anyone leaves the cabin. A blocked landing pauses only the file above it. Each arrival uses the building's own stairs and post assignment. The check flies a squad to the post office and blocks one landing during descent, then checks that both files reach their posts.
* **Check points.** [EngineeringChecks](../Assets/Editor/EngineeringChecks.cs) covers flight, the deck, weapons, repeat sorties and loss. At mission mass the model predicts 1.454 MW and 448 kg/h for the hovering Apache, 1.002 MW at 40 kt. A single engine can sustain the latter only. The equivalent Black Hawk hover estimate is 1.877 MW and 552 kg/h. Mission averages in FM 3-04 include forward flight.

[Landing](../Assets/Scripts/Simulation/Landing.cs) uses the longest design aircraft, [Mi-17 D ≈ 25.35 m, Czech CAA p. 7](https://www.caa.gov.cz/wp-content/uploads/2024/03/ZSLZ-Mi-8_Vydani-6.pdf#page=7). [ICAO 9261 part II §§3.2–3.3](https://www.bazl.admin.ch/dam/en/sd-web/OoMn9cGIEUCc/Heliport%20Manual%209261_cons_en.pdf) gives a 0.83D touchdown surface, a 1.5D approach area and another 0.25D each side. With the [Mi-8 model](../Art/mi8.py) turning length of 25.352 m this gives a 21.04 m square and 25.35 m protected radius. The terrain check approximates the 2% and 4% grades. The 6 × 12 m supply bay starts 2 m beyond the circle for vehicle clearance. Elsewhere require one aircraft length clear in every direction using [EASA’s daytime footprint](https://www.easa.europa.eu/en/downloads/21720/en#page=104) free of obstacles. The ground under the rotor may slope up to 7° (`Landing.FieldGrade`), what the US Army pathfinder manual FM 3-21.38 §4-13 accepts without caution, as given in [Esri's landing zone function](https://doc.esri.com/en/arcgis-allsource/latest/analysis/imagery/raster-functions/slope-reclassify-degrees-for-hlz-suitability-function.html). The machine itself stands on [15° across and nose up](https://Lockheedmartin.com/content/dam/lockheed-martin/rms/documents/black-hawk/8365_S-70_Brochure_3.1.19.pdf). Its own people on foot keep half a length, the edge of the rotor. On 37 m grid points where a man can walk, the median way to the nearest site fell from 106 to 41 m on Red Salt and from 57 to 33 m at the Foundry when the 5° over the whole clear circle were dropped; at Fallujah it stayed at 65 m. Negative elevation stands in for water until there is a water mask.

`PadHeight` integrates fill under the level surface, including the 52 mm bed. The [AM-2 installation rate, FM 5-430-00-2 figure N-11](https://www.marines.mil/portals/1/MCRP%203-17.7B%20z.pdf#page=351) is 163 ft² per person-hour, about 29.2 person-hours for the square. The excavator digs the bed and the fill, then its driver and the staff of three lay the mat on the common work clock (`Laws.MatRate`): 55 s on flat ground, 22 s with six riflemen. The price of 225 supplies is a trial figure owned by Units. A [50 US gal/min pump](https://media.defense.gov/2024/Feb/13/2003393259/-1/-1/0/ARMY_SBIR_244_R8.PDF#page=6) and [6.7 lb/US gal JP-8](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/F6F201FE-78E6-481C-9DE4-C7617F09579F-1275122645994/uh-1/cap6.pdf#page=2) give 2.53 kg/s. One delivery per full tank, 300 ft/min normal descent and the half-health engine threshold are game assumptions owned by Helicopters.

## Driving

[`Laws.Pull`](../Assets/Scripts/Simulation/Laws.Drive.cs) gives acceleration on level hard ground in m/s².
Let `P = share × kW / tonnes` and `r = rolling × g`. At speed `v` in m/s the engine allows
`a = (P / v − r) / spin`. For the start, constant force brings power up linearly in two seconds.
The triangle of unused work equals the old one-second start allowance. Solve
`(spin × a₀ + r) × (2 s × a₀) = P` for the positive root. Use `a₀` from rest to `2 s × a₀`,
where the two accelerations agree. Every current chassis reaches the power curve before 20 mph.
`RoadUser.ChangeSpeed` still eases in the clutch below 1 m/s and eases off near the speed limit.

| Drive | Power share | Rolling | Rotating mass factor |
| --- | ---: | ---: | ---: |
| Tracks | .549 | .0312 | 1.20 (estimate) |
| Wheels | .538 | .011 | 1.05 |

The [Abrams sheet](https://international.gdls.com/english/products/ABRAMS/M1A2.pdf#page=2) gives 17 mph up 10% and 4.1 mph up 60%, the two points for tracked power and resistance.
For wheels see [rolling resistance](https://x-engineer.org/?p=4832) and the [inertia estimate](https://swash17.github.io/SwashSim/ChapterMaxAccel.html) at a reduction of two.
The [GAZ-33081 test table in Gruzovik Press](https://www.gruzovikpress.ru/article/3984-polnoprivodniy-gruzovik-gaz-33081-sadko-iz-nijnego-novgoroda/) gives factory results at 6,735 kg with 90 kW. Its 60 km/h time sets the wheel share. The 80 km/h result checks it independently. The workshop truck in the roster uses 86 kW and 6.30 t.

Straight starts at 20 Hz with the road limit above the timed speed, including clutch engagement.
The [M113 comparison](https://man.fas.org/dod-101/sys/land/m113.htm) uses the table's combat weights and engine ratings. The game's 69.3 t Abrams is heavier than the reference M1A2.

| Start from rest | Previous | Now | Published |
| --- | ---: | ---: | ---: |
| GAZ-33081 to 60 km/h | 14.95 s | 25.80 s | 25.8 s |
| GAZ-33081 to 80 km/h | 23.65 s | 48.15 s | 43.2 s |
| Abrams to 20 mph | 8.35 s | 8.25 s | 7.2 s |
| M113A3 to 20 mph | 8.05 s | 7.95 s | 7.8 s |
| M113A2 to 20 mph | 9.75 s | 9.60 s | 11.0 s |

**People in the road.** `Clearance` searches at least one service stop (`Routes.StoppingDistance`) plus one step and room for the hull and casualty.
`Routes.StopSpeed` works on the distance left after that clearance. Braking can reach .8 g if someone enters the lane late.
If someone appears inside the shortest possible stop, the swept hull still cannot pass through them.

**Speed.** `VehicleLibrary.Reference` keeps road and dirt speeds separate. For a missing dirt-road maximum, use the class median. If a closer relative with the same running gear and no greater weight has a published maximum, cap the estimate at that speed. The [Worldwide Equipment Guide](https://upload.wikimedia.org/wikipedia/commons/5/53/OPFOR_Worldwide_Equipment_Guide.pdf#page=17) (2000/2001, PDF pp. 17 and 66) defines its off-road maximum on dirt roads. Average cross-country speed is unknown for the cargo trucks. The game uses the dirt limit on all unsurfaced ground. It has no separate speed for a loaded column.

| km/h | Vehicles | Measurement or estimate |
| ---: | --- | --- |
| 48 | Abrams | [Maker](https://international.gdls.com/english/products/ABRAMS/M1A2.pdf#page=2), cross-country 30 mph |
| 45 | BMP-3 | Its own entry, p. 99 |
| 45 | T-90M, ZTZ-99A, TOS-1A | Modern tank median |
| 35 | T-62 | No figure for the T-62M on p. 148. The lighter T-55 on related running gear (p. 146) limits the estimate to min(45, 35) |
| 45 | Bradley, M1064A3, AFT-10 | Tracked carrier median |
| 30 | MT-LB, 2S1 | Their own entries, pp. 79 and 225 |
| 60 | ZBL-08, PLL-05, pickups, CSK181, CTL-181A, HMMWV, UAZ | Wheeled carrier median (BTR-60, BTR-80, 1V18 and 2S23, pp. 71, 75, 202 and 252). Light vehicles use this class for lack of a separate sample |
| 35 | BM-21 | Its own entry, p. 235 |
| 35 | All four cargo trucks and excavators, HIMARS, PCL-181, MaxxPro, Typhoon-K, Hiace, bus, workshops | Truck median. The sample in km/h is GAZ-66 35, ZIL-131 35, Ural chassis 35 and 40, MAZ-543 35 and ASTROS 40 |

**Long curves.** A driver steers for the point of his road he reaches in 1.5 s (`LookSeconds` in `Movement.cs`), at least a hull length and at most 12 m ahead. Drivers look at a bend 1 to 2 s before they reach it: [Land and Lee 1994](https://www.nature.com/articles/369742a0), read in the abstract only.

**Coming round before the stop.** Where a bearing is ordered, wheels leave their road early and come round in steps of 20° on a circle on which the fixed axle rolls at 1.3 times its turning radius, and which it leaves facing right. Then they go straight while the rack unwinds (pace on the lock times lock angle over rack rate) and for two lengths from the middle of the hull to the axle: what a hull points beside its way falls by e over each such length. A machine whose arm turns all round lies along a trench with whichever end is nearer, unless the line bends by more than the 45° one can back round. Backing along it as it digs, the axle steers at a mark on the line two of its own distances off (`Step` in `WheelSteer.cs`) (`LeadIn` in `People.cs`). Who stands within 10° of the bearing doesn't start again for it (`Park` in `WheelSteer.cs`). All four **by eye**, owner movement.

**An excavator on a line** stands only where its arm reaches the face once the hull lies along the line: the face is at least the arm's distance from the middle of the hull behind it, less half the cut's width (`WorkPad` in `Orders.cs`, the same as `Person.ArmReaches`). It doesn't go back to a stand it couldn't work from (`Assignment.Tried`).

**Setting up field jobs.** These are play choices. Two people securing an abandoned vehicle need 12, 20 or 30 seconds by hull class (`CaptureTicks`). The same crew at the same hull keeps its eight seconds of repair preparation for a minute after stopping (`Person.Setup`). The cable takes six seconds to hook up (`Tow.TakeUp`). A field telephone takes three seconds to connect plus `Laws.MarchTime` for the cable between stakes. Work time excludes travel to the job.

**Wire and guy ropes in hand.** `FieldView.PhoneWidth` uses the widest face of [WD-1/TT field wire](https://www.radionerds.com/index.php/WD-1/TT), two insulated conductors of up to 0.088 inches each (4.47 mm together). The same width runs between the terminals. `FieldView.Cord` uses [10 mm braided shelter line](https://www.takealot.com/livelekker-3-m-guy-ropes-with-adjusters-for-tents-gazebos-2-pack/PLID70677520) as a stand-in for the camouflage net's guy rope. Checked on the software rig at 15 and 40 m.

**Salvaging a wreck.** `SalvageCrews.Seconds` passes 16, 32 or 54 man-hours for an unarmoured hull, light armour or a tank through `FieldSeconds` and `Laws.WorkSeconds`. These are play choices for taking useful parts in the field. Published [vehicle dismantling costs](https://www.mech.kuleuven.be/lce2006/178.pdf#page=3) do not establish field recovery times for these classes. At 7.5 game seconds per man-hour, three fitters count as 4.5 hands and an excavator counts as six, as on a bridge. They take 26.7, 53.3 or 90 seconds and 20, 40 or 67.5 seconds respectively, excluding travel and turning. One fifth of the original national purchase cost, rounded to whole supplies, gives a truck's old return of 30. The side doing the work receives each whole supply as it comes off. The fraction stays on the wreck across interruptions, even if the next crew belongs to another side. The chassis clears ten seconds after the last part comes off.

**Pushing a wreck.** A lost hull lies there until it is salvaged. On tracks a driver pushes one away that shuts his road or that he could only go far round. `Laws.ShoveSpeed` is the power at his tracks over what the wrecks drag and what rolling takes: v = 0.52 · P/((μ m + r M) g). μ is the friction of the ground (`Laws.HullGrip`, .8 on pavement), m the mass of all the wrecks in front of him, M and r his own mass and rolling resistance. Where μ m + r M is more than his grip on M he can't move them, so a tank pushes lorries and most carriers but not another tank, and nobody pushes on wheels. A push beside the middle also turns the wreck, after quasi-static pushing with friction under the whole hull (K. Lynch and M. Mason, Stable Pushing, Int. J. Robotics Research 15, 1996, 533–556). A wall it leans on turns it back in line. He goes round instead where that takes less time than pushing it 32 m, as far as he looks for a way past.

**Backwards.** `ReverseSpeed` is the published speed in reverse gear at the same map scale (`Laws.DriveScale`).

| km/h | Vehicles | Measurement or estimate |
| ---: | --- | --- |
| 32 | Abrams | [GAO/NSIAD-92-94](https://www.gao.gov/assets/nsiad-92-94.pdf), p. 20: "about 20 miles per hour" |
| 11.3 | Bradley | Same page: "approximately 7 miles per hour" |
| 11.3 | Other tracked carriers and guns | No figure found, the Bradley's stands in |
| 4.6 | T-90M | One reverse gear, reported as [4 to 5 km/h](https://www1.ru/articles/2026/12/05/axillesova-piata-t-90m-proryv-sdaet-nazad-so-skorostiu-5-kmc.html) |
| 17.3 | ZTZ-99A | **By eye**, unchanged. No firm figure |
| 7.3 | T-62 | **By eye**, unchanged. No firm figure |

**Backing or coming round.** A tracked driver whose road lies behind him compares three ways once a second: back all the way, back some of the way and come round there,
or come round here. Each costs its seconds: metres ÷ `ReverseSpeed` or ÷ `OffRoadSpeed`, degrees ÷ `PivotRate`. Every second counts as much more as the
reported weapons that see him there make it cost by the plate he shows them (`KnownFire.Pace`, see [a road in known fire](#a-road-in-known-fire)). Where nobody sees him it is the time alone.
A short reverse can keep the stronger plate towards a gun. A long withdrawal in a slow reverse gear can cost more exposure than turning at once.
Once backing or turning, he keeps to it unless that exposes the weaker end to a reported weapon or the way closes.
A new road gets a fresh decision. `Person.ChooseEnd` applies both to moves under orders and to breaking off under fire. The player's reverse order (Shift+right-click) always backs, on wheels too.
On wheels he weighs the same three ways, but only from a place where a reported weapon sees him or while he is shot at. In peace he turns round. Backing goes at 3.6 m/s,
and coming round is the arc on full lock (`AxleLayout.LockSpeed`). Where neither side has room for the half circle he goes to and fro, at the 2.6 m/s of backing round a bend (`WheelSteer.BendBack`).

The 40 km/h on p. 236 belongs to a five-tonne Ural chassis. The long Ural-4320-50911-40 carries ten tonnes and has no separate dirt measurement. The Ural takes min(35, 40) = 35 km/h. The Dongfeng EQ2102 takes the same median without a closer figure. The [Ural handbook](https://shop.uralaz.ru/upload/iblock/177/gbi0hzkra33fxegptx403q43t7harkm0.pdf#page=11) (pp. 11 and 17) gives 85 km/h on the road with the radial tyre fit used here. The [Dongfeng distributor](https://www.eastwindtrucks.com/en/products/eq2102-family/eq2102/) gives 90 km/h.

**Hills and soft ground.** [`Laws.GroundPace`](../Assets/Scripts/Simulation/Laws.Soil.cs) gives the driver and route finder the same speed limit.
Each metre of the height survey gives a gradient from the mean rise of opposite edges, in half centimetres per metre. Bridges use deck height.
The component along travel is the signed grade i = tan θ. The cross-slope component costs no climb.

At steady speed the wheels or tracks supply ηP = m g v (r cos θ + sin θ). Use kW and tonnes for P and m, including a known load,
and the same delivered fractions η as `Laws.Pull` (.549 tracks, .538 wheels). Multiply v in m/s by the vehicle's existing map speed scale.
The road and cross-country ratings are ceilings. A descent with r + i ≤ 0 keeps the ceiling. Level roads keep the original speed exactly.
`VehicleSpec.GroundSpeed` still lets drivers coast down to their cross-country rating. A bank or soft patch ahead can require braking.

Total resistance r is a fraction of weight. Firm road values come from the start law. The other entries are terrain estimates within the ranges below.
The rut calculation in [Vehicle footprints](#vehicle-footprints) counts only compaction. Adding that again would count part of the resistance twice.

| Ground | Tracks | Wheels |
| --- | ---: | ---: |
| Road | .0312 | .011 |
| Firm field or packed earth | .06 | .07 |
| Loose sand | .12 | .17 |
| Ploughed field | .14 | .15 |

[WES sand tests, pp. 45–50 and table 5](https://apps.dtic.mil/sti/pdfs/AD0409691.pdf) give .087 for tracks and about .05–.20 for trucks on moist beach sand.
The [ERDC mobility model, appendix C](https://erdc-library.erdc.dren.mil/bitstreams/81b728f8-868a-4ef8-e053-411ac80adeb3/download) uses .145 for an M1A1 on dry sand.
[WES field runs, pp. 39–43](https://apps.dtic.mil/sti/pdfs/AD0883199.pdf) cover .08–.16 for an M113 and .11–.19 for an M35A2 on yielding ground.
The coefficients stand for surface classes. There are no measurements of every chassis on the two maps.

Rimewater sets the air to −15 °C and assumes a 10 cm boot depression off the cleared roads and decks. Both are scenario inputs.
[Pandolf et al., 1976](https://doi.org/10.1080/00140137608931583) measured walking energy per distance proportional
to `1.18 + 0.089 × depression in cm`. At equal walking power, `Laws.Ground.Walk` multiplies the usual grade factor by
`1.18 / (1.18 + 0.089 × 10)` for walking and its route estimate. This extrapolates level walking to slopes.
Sprinting, crawling and engine drag keep their own laws. The study measured none of those.

The lower speed already shortens the recorded stride. In `Performer.WinterStep` the swinging boot also clears up to
one print depth, returning by the take's next plant. The time unit is free fall through that depth, √(2h/g).
The standing stamp uses two units each to shift weight, lift and recover, one to drop. Those proportions and the
wait of one to two ordinary rest intervals (25–50 s) before a stamp is eligible are animation choices, not measurements.

**Sound in snow.** `Laws.Air` takes each land's own temperature: at −15 °C and an assumed 85% humidity ISO 9613-1 gives 322 m/s and 46 dB/km at 4 kHz, against 338 m/s and 30 dB/km on the autumn map, and 10 against 4 dB/km at 1 kHz.
Open snow sends little back. `Laws.SnowReturn` takes the pressure reflected at 500 Hz from Delany and Bazley's impedance for flow resistivities of 20 and 200 kPa s/m², [measured for seven snow covers and for grassland](https://ntrs.nasa.gov/api/citations/19910007374/downloads/19910007374.pdf): 0.44 against 0.84. So a snowy hillside answers a shot at 0.53 of its usual strength.
The same paper has a pistol shot over snow fall as r^−1.75 (mean of seven days) against r^−1.1 over bare ground, 3 Pa instead of 16 at 60 m. Those microphones lay on the ground. With the ear at 1.6 m the same model takes 10 to 17 dB from a distant sound between 125 and 250 Hz and nothing above 500 Hz. The mixer has no filter for that band, so this part is **not in the game**. A lower treble would be wrong for it.

`SnowTracks` stores compressed ground only for the current view of a battle. The map keeps a single byte per sample,
up to four samples per metre. Tracks persist off camera, clear on rewind and show through actual ground observation only.
Tyre separation and tread come from the vehicle. Footprints use the animation stride at average stature.
The print contrast, grain and frozen river margin are art choices. Ice grants no crossing.

For men on foot, [Irmischer and Clarke, equations 2 and 4](https://escholarship.org/content/qt9m37m9hw/qt9m37m9hw.pdf) fitted the paths of 200 cadets.
For S = 100i, f(S) = .11 + a exp(−(S + b)²/1800), with (a,b) = (1,5) on a road and (.67,2) off it.
`Laws.FootGrade` multiplies the man's level pace by f(S)/f(0). On a 20% field slope that gives .80 going up and .86 coming down.
It uses the shape of the walking curve for running and loaded movement too. The cadets navigated without packs.

**Which way he goes.** `Routes.Ride` counts metres of level road, or level walking for infantry. Each metre costs the ratio of level speed to the speed there.
`Routes.WalkReach` spends the level metres from `Laws.MarchReach` on those same cells to forecast where a squad will be, including part of the final metre.
For vehicles the coarse guide takes the quickest of four samples per eight-metre block. It uses the level estimate for walkers who can skirt a bank inside a block, and around reported weapons where only part of a block may be exposed. The cell search, straightening and comparison with known fire use the individual metres.
Known fire multiplies time exposed. A trench, a gap or a bend adds the same time on a road as off it. Below 24 m the direct test ignores distant roads.
`Routes.Least` estimates the best time on level ground. A clear straight line within 8% of that estimate saves the search. The same tolerance keeps a straight approach when a detour would barely save time.
`RoadChecks.GroundSpeeds` checks unchanged level travel, uphill and downhill, load, driver agreement with route time, and paths around a ridge and sand.
On a road he drives down his own half, or as far over as two like him pass each other, and never beside it (`Routes.KeepRight`).

**A tank's line through a bend.** Speed in a bend is the root of sideways grip times radius, so the best line is the one that bends least in the room there is
(`Routes.Sweep`: each point moves to where the bending of its neighbours is smallest, first every 8 m, then 4, then 2). Bends he takes as fast as the ground
there lets him go stay as they are (`Laws.GroundPace.Limit`). On a bend of radius R the outer front corner of a hull with half width b and half length l reaches
√((R + b)² + l²) − R from its middle (`Routes.SweptHalf`): half the width on a straight road, half the diagonal on the spot. The road keeps that and 0.3 m
(`Routes.Leeway`, **by eye**, owner movement), and at the points of the line the root of that squared plus half their spacing squared, because a corner
between two points is nearer to the straight line than to either. Under known fire he keeps the road he chose for its cover where the wide line costs more than
an eighth on top (`KnownFire.Dearer`). In 414 quiet drives over both maps tanks arrive 0.6 ± 0.4 s sooner and infantry fighting vehicles 1.1 ± 0.4 s, of 40.
The driver looks at a point ahead, and straight to it he leaves his road by the way there times the angle ÷ 8,
a chord's height. He looks only as far as that stays inside those 0.3 m (`LookAhead` in `Movement.cs`). Wheels still take the older line.

Before pricing grades and soft ground, the average over 42 ways between yards and towns per map was as follows.

| | Way | On the road | Time by the law |
| --- | ---: | ---: | ---: |
| Supply truck, Red Salt | 664 → 768 m | 26 → 99 % | 110 → 58 s |
| Supply truck, Foundry | 526 → 575 m | 49 → 100 % | 72 → 43 s |
| Abrams, Red Salt | 664 → 708 m | 26 → 84 % | 89 → 77 s |
| Abrams, Foundry | 526 → 548 m | 49 → 90 % | 65 → 58 s |

The coarse guide knows from every point how far the next road is (`Frontier.Ahead`), and the cells are only searched along its way, a block to either side, as round known fire.
200 ways on each map: 0.6 ms on average for a tank and 0.9 to 1.05 ms for a truck on the test machine, against 0.5 ms for the shortest way without roads. The ways are the same to within 1 % of their time as those of a search over all cells.

**The convoy's lane.** The lane an army's deliveries come in by is paved, but no road for anybody else (`Routes.Reserve`). A driver on it meets the convoy, and the convoy waits.
As long as it counted as a road, the convoy was held up for as much as 79 s in ten minutes and an army lost up to two of its 14 deliveries. Now it is 0 to 2.5 s, as it was before drivers looked for roads.

**Excavators** drive to the site on their own wheels, by the same law as trucks. Nobody prints their off-road speed, so they take the truck median above.
The arms of the E195A and the SY155W turn all the way round, so they work from where they stop. The two JCBs dig over the tail: the driver stops 5.5 m off, backs round until the work lies within the quarter turn it swings to each side. Before a line that is longer than the arm reaches from there, all four first face the way it goes (`Person.FaceWork`, `Skirmish.WorkStand`).
A machine keeps digging while it drives on beside a line, as long as its arm reaches the face. A tail arm reaches from where it is hinged, 3.17 m (HMEE) and 2.47 m (3CX) behind the middle of the hull, so it leads the face by that and 1.5 m more. The bucket may land short by half the width of the cut. Of the two sides it takes the one it can follow farther, which is the outer side of a bend.
In 256 trenches of eight shapes on flat ground in eight directions the U.S. and Rebel machines took 2 % longer than the law, the Russian 1 % and the Chinese 8 %, which digs faster than it drives on sand. Two right-angled bends in opposite directions cost one change of sides on top, 10 to 17 s.
Once its forward base stands, the computer sends an excavator without a job back behind its main base (`Rest` in `Rear.cs`). Before that they stood where they had finished: in 192 battles from the same starts the four armies lost 145 excavators, now 92, Russia most of all with 54 and now 33. No source says so. It is our own order, and the wait of half a minute and the 60 m that count as back are set by eye.
It starts the battle behind the yard too. In front it stood across the road on which the trucks leave.
Set by eye: these distances, and how fast a backhoe swings, 60° a second. No sheet opened gives that. The two other machines keep the swing of the tracked ones they replace, 11.4 and 10.7 rpm.

**How long a drive takes.** `Laws.Underway` estimates the share of available speed drivers sustain from start to halt. It comes from 300 solo drives against `Routes.Least`, covering every vehicle except excavators from the yard to every town on both maps.
It spreads by .13. Ambulances reach .50, supply trucks .61, tanks .68 to .83, so a tank is there a little sooner than planned.
Whoever plans asks `Commander.DriveTime(vehicle, from, to)`. It looks for no way.

**The scale.** `Laws.DriveScale` is one compression of driving speed for all vehicles. It is fixed by the pace off the road, because that carries the fighting, and was accepted on 26 December 2026.
Back then it followed from a condition: with the old routes, which took the shortest way and knew no roads, the average drive of what the armies buy took 99 s from a yard to a town, as long as with the speeds set by eye.
Vehicles counted as often as the armies buy them, 1,136 purchases in 72 battles. Every vehicle drove every way alone: 99.2 s by eye against 105.8, 102.1 and 98.0 at .476, .50 and .53.
**It is not fitted again when routes get better.** By the roads the same average drive takes 76 s. Keeping 99 s would have needed .315, and trucks off the road would have been about as slow as men on foot.

**Men on foot beside it.** The rifle squad’s nominal pace is 2.65 × 1.22 = 3.23 m/s before individual and ground adjustments (`Profile` in `Company.cs`). The US Army's normal pace on a road is 3 mph, 1.34 m/s, and 4 to 5 mph, 1.8 to 2.2 m/s, only over short distances
([FM 21-18, 1950, paragraphs 19 and 25](https://ciehub.info/ref/FM/21-18_1950.pdf#page=20)). At the ordinary road pace the ratio of driving speed to walking speed retains .52 × 1.34 / 3.23 ≈ 22% of the real ratio.

**Estimates among the data.** Pickups 124 km/h and Hiace 106, computed from power because the published figure is for a lighter body or missing. CTL-181A: speed and engine of the CSK181.
AFT-10: chassis of the ZBD-04A.
Bus: 60 km/h, and 164 kW from its timed start, 15.4 s to 48 km/h.

**Load on the road.** `Laws.LoadTonnes` gives stores and passengers the same mass in every vehicle.
The smallest cargo truck must take 360 stores with all twelve places occupied. Use the
[EQ2102 off-road rating](https://www.eastwindtrucks.com/en/products/eq2102-family/eq2102/) of 3,500 kg
and the flight rule's 290 lb (131.54 kg) for each equipped passenger. One store therefore weighs
(3,500 − 12 × 131.54) / 360 ≈ 5.34 kg. This is a capacity estimate. The game has no fixed mix of goods to weigh.
A supply run with 120 stores carries 0.64 t. On a return run only stores still aboard count.
For a kerb mass, count occupied seats from boarding until dismount. Leave the fixed driving crew in the base mass estimate.
`Ride.Kerb` is true only for vehicles with a separately recorded kerb mass and payload. All other entries
keep their combat or gross weight, including estimates where the fit is uncertain. Adding the same load
again would count it twice. Ratings serve only to check that the load fits. Pull, ground pressure and suspension
use the same tonnes. The drawn dip and tilt reach their previous full-load values at 3.5 t.

| Ground carriers | Roster mass in tonnes and source | Treatment |
| --- | --- | --- |
| Supply trucks | [M1085A1 9.846](https://generalstaff.org/CDA/Veh/FMTV/FMTV_M1085.pdf#page=2), [Ural 9.640](https://shop.uralaz.ru/upload/iblock/177/gbi0hzkra33fxegptx403q43t7harkm0.pdf#page=11), [EQ2102 without winch 6.920](https://www.eastwindtrucks.com/en/products/eq2102-family/eq2102/), [KamAZ 9.700](https://kamaz.cz/en/catalogue/kamaz/kamaz-6x6-43118-flatbed) | Kerb plus actual load. The latter two use distributor figures. KamAZ operating weight stands for kerb. |
| Fighting vehicles | [Bradley 29.03](https://www.govinfo.gov/content/pkg/GOVPUB-Y10-PURL-LPS72585/pdf/GOVPUB-Y10-PURL-LPS72585.pdf#page=96), [BMP-3 18.7](https://roe.ru/pdfs/pdf_6378.pdf), [ZBL-08 21](https://weaponsystems.net/system/1199-ZBL08), [MT-LB 11.7](https://weaponsystems.net/system/683-MT-LB) | Combat. Bradley matches 32 short tons for A2 ODS. CBO table A-2 gives 33 for A3. MT-LB uses the original carrier. Both are proxies. |
| Other carriers | [MaxxPro 17.17](https://afvdatabase.com/usa/m1224maxxpro.html), [Typhoon 15.7](https://www.army-guide.com/eng/product5126.html), [CSK181 8](https://www.sohu.com/a/164814878_117833), [HZJ79 3.2](https://cdn.pktrucks.com/specsheets/to5114-toyota-land-cruiser-hzj79-4x4-pickup-specification.pdf) | Combat or gross. Typhoon weight basis is unclear. The pickup uses the base vehicle's gross rating. |
| Ambulances | [M997A3 5.49](https://amgeneral.com/wp-content/uploads/2019/12/M997A3-Ambulance.pdf#page=2), [UAZ 2.88](https://www.uaz.ru/data/uploads/uaz/originals/manual-sgr-2024-okt01.pdf#page=20), [CTL-181A 10.5](ROSTER.md), [Hiace 3.2](https://xr793.com/wp-content/uploads/2023/10/2012-Toyota-Hiace-Saver-AUS.pdf#page=6) | Gross. Hiace uses the base van. CTL-181A is a roster estimate with no verified medical conversion mass. |
| Bus and workshops | [Vicinity 13.7](https://www.bctransit.com/wp-content/uploads/69/249/30-Vicinity-Specifications.pdf), [GAZ-33081 6.30](https://gazavtomir.ru/info/teh/exploitation/sadko/4/), [GAZ-66 5.94](https://ivms.mil.gov.ua/wp-content/uploads/2023/01/avtomobil-gaz-66-ta-jogo-modyfikacziyi.pdf#page=8) | Gross ratings of the base vehicles. |

## Snow on vehicles

`Laws.Snowfall` gives the layers of flakes that settle on level ground in a second. Falling snow is what limits the sight on
Rimewater (`Land.Snows`, 5 km), so its extinction is known (`Laws.Extinction`, Koschmieder). A particle much larger than the
wavelength takes twice its own outline out of the light, so a cubic metre holds half the extinction in flake area. That area comes
down at 1 m/s, rounded for aggregates. Flakes land at random, so `n` layers hide `1 - exp(-n)` of a surface.

Weather follows the sun (`Vale.Haste`). On the warmer maps each second advances the weather 90 seconds by day and 180 by night.
At 51.56° N with a solar declination of −23.44°, Rimewater gets 7.59 hours of daylight (`Laws.HourAt` at the horizon).
The same eight minutes of play between dawn and dusk and four overnight give 56.9 and 246.2 seconds per second respectively.
From the 10:30 start the sun sets after 335 seconds. Daytime snowfall adds 0.017 layers per second, covering 64% after one minute and 87% after two.

By eye: four layers after a night, a third left after 20 m of driving, the slope at which steel sheds it (about 23 to 45 degrees),
and the bare patch over the engine at about half the hull's width. The surface has the colour of the map's own ground.
`FieldView.FieldWear` keeps the layers for each vehicle, `Glazing.shader` (`SnowLies`) draws them. Owner: Vehicle and weapon models.

## Breath, exhaust and snow in a frost

Everything here asks `Land.Celsius` and is picture only. Owner: Effects.

* **When it shows.** Warm damp air that comes to `n` times its volume in cold air keeps 1/n of its extra heat and of its extra water.
  What is above the water that air of that temperature can hold (Magnus) hangs in it as fog, as in the trail of an aircraft
  (Schmidt 1941, Appleman 1953). Snow falls in air that is at least full by ice, which is 86% of what water would let it hold at -15 °C. It is taken as 92%, **by eye**.
* **How white it is.** The water settles on the grains in the air, so its drops have the radius `(3 w / 4πN)^(1/3)` for `w` grams and
  `N` grains, and a metre of it takes `1.5 w / r` of the light. Air has 10⁴ grains in a cm³, the upper end of what
  [towns have](https://acp.copernicus.org/articles/21/17185/2021/acp-21-17185-2021.html). A kilogram of fuel leaves 3.3 × 10¹⁵ from a diesel
  lorry and 3.9 × 10¹⁴ from a car ([Ban-Weiss et al. 2008](https://escholarship.org/content/qt7k75r4bf/qt7k75r4bf.pdf)). So drops of breath are 5 µm in radius,
  those of diesel .3 µm, and thin water still makes a white plume.
* **How long it lasts.** Only eddies smaller than a puff pull it apart: `dr/dt = (ε r)^(1/3)` with `ε = u*³ / (.4 z)` (Richardson 1926,
  Batchelor 1950). In the map's breeze a breath is gone after about three seconds and a lorry's exhaust after about three and a half. The jet out of a mouth or a pipe stops within its first
  hand's breadths.
* **Breath.** 34 °C and full of water ([airway temperature](https://ar5iv.labs.arxiv.org/html/2211.14494)). .75 litres sitting still and 1.92 at heavy work
  (ICRP publication 66), at 2 to 7 m/s, **by eye**. Four puffs over the first half of every breath out, in time with the chest. It is drawn where the picture is at most 25 m high,
  which is a choice for this game.
* **Idling engines.** 1.45 kg of diesel an hour for 300 kW ([idling lorries](https://dieselnet.com/tech/emissions_idle.php)), 60 kg of air to one of fuel
  ([idling diesel](https://image-ppubs.uspto.gov/dirsearch-public/print/downloadPdf/11761396)) and 14.7 in petrol. **By eye:** 80 °C at the end of the pipe, no source
  was found, and a pipe 10 cm wide. A turbine blows out 480 °C and shows nothing.
  It leaves by the pipe of each model (`FieldEffects.Outlet`, from where `Art/` lays the soot) and blows out over the nearest side. The M1085 has
  it behind the cab, where the HIMARS on the same chassis does. The KamAZ-43118, the MaxxPro, the CTL-181A and the two GAZ workshops show no
  outlet, so theirs is **by eye**.
* **How a plume swings.** Wind near the ground swings about its mean by 1.92 u* to the side and 1.25 u* up and down (Panofsky and Dutton 1984,
  `Laws.Sideways`, `Laws.Upward`), with u* from the wind at that height (`Laws.Friction`). Each puff keeps the gust it was let out into, so a plume
  bends, bunches up and tears. **By eye:** two thirds of the swing are the gust that also bends the grass, a third differs from puff to puff.
* **How it thins and climbs.** `Mist.Veil` early and halfway gives how white a puff is over its life. Its warmth lifts it by `Laws.SmokeRise`, the law
  for the smoke of fires: a lorry's by most of a metre.
* **On sunlit snow.** White on white hardly shows, in life as here. What shows is the shadow. Puffs overlap, so the middle one of every three throws it for all three: as wide and as dark as theirs together.
* **Snow under a rotor.** [Pomeroy 1989](https://research-groups.usask.ca/hydrology/documents/pubs/papers/pomeroy_1989.pdf): loose dry snow moves from a friction velocity of .2 m/s on,
  which is 3.7 m/s of wind at .3 m.
* **Snow behind wheels and tracks.** A print presses down 10 cm (`Ground.PrintCm`) of snow of 150 kg/m³, and it flies from 13 km/h on. **By eye:** three
  hundredths of it stay aloft. At 45 km/h the clouds stand little more than half the usual way apart, because gaps show in white.

* **The edge of river ice, the rail in snow, firs in the way.** All **by eye**. The lip breaks in bites of 6, 1.9 and .52 m, each turned against the last
  (`River.shader`); a railway shows 0 to 32% of its bed through the snow and its rails unbroken (`AmberGround.shader`); a fir with somebody
  behind it goes to a quarter in .3 s, its trunk to nothing, and keeps its shadow (`ThroughHouses.FirLeft`). Snow on a street lies by the
  same rule as sand in a dry city (`StreetDust`): thick along the kerb, thin between the wheels, gone where they run, together a third of the
  tarmac. `tyre_marks` in `Art/ground.py` drives the cars over Foundry's and Rimewater's streets by the law of a dry city (`traffic`), with less
  sway: 24 cm, and by eye 25 to 100 cars an hour each way by width. The snow of the field covers the pavement from about a metre behind the kerb.

Looked at in pictures drawn with the game's own `Weather.shader` outside Unity: men at 5 and 10 m of picture height, an idling lorry and car
at 9 and 14, a lorry at 15, 30 and 45 km/h at 30, a hovering helicopter at 60.

## Vehicle footprints

`VehicleSpec.Contact` returns mean pressure in kPa, depth under the vehicle in metres and
compaction resistance in kN. It reads mass and tread from the ride table, adds the load in tonnes
and uses the support points from the unposed prefab.

For each belt the supported run is the number of loaded shoes times their pitch. The
centre shoe is the belt pivot. At each end the heel may still touch when its pin has
risen by half a pitch along the roller. The small-angle rise is pitch²/(8 × radius).
The extra 5 mm of relief comes from checking the unposed shoe soles against the ground.
The Abrams has 25 supporting shoes on each side. At 69.3 tonnes on 6.15 m², pressure
is about 111 kPa. Dry sand gives 92 mm under load.

For tyres, the contact area divided by tyre width and diameter is dimensionless.
[Michelin off-road tyre specifications, p. 6](https://autoline.de/img/pdf/4/b/1684767193968563351/Michelin%20off-road%20TYRES%20data%20specifications%202018_2.pdf#page=6)
give footprints in cm² at stated loads. The 7.50 R16 XS at 800 kg gives 377 across
country and 542 on sand. The 395/85 R20 XZL 2 at 3,640 kg gives 1,155 and 1,584.
Interpolate the ratios by diameter between these two references. Treat other sizes
as the nearest class outside that range. This interpolation, equal load per tyre,
and a fixed footprint as cargo changes are **estimates**. The bus counts both
tyres at each rear hub. Pressure is load divided by area, independent of the value
printed on an inflation gauge.

A man's step asks the same function (`Laws.BootDepth`). [Schulze et al., tables 1 and 6](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC3671556/)
measured 31 soldiers of 81.7 kg on average with 21.13 kg of helmet, vest, pack and rifle: 198 cm² of sole on the ground while one
foot carries everything, so 51 kPa. That sinks 45 mm into dry sand, 15 into ploughed soil, 4 into a field and 2 into packed earth, and
nothing into a street, where only dirt off the sole stays. The sides of
a print in dry sand run in at the 28° of friction in the same table, so there it is a soft dish. Its floor keeps the colour of the
sand and gets the sun wherever no side shades it. Of the sky it sees what the middle of a long groove sees, 1 ÷ √(1 + (depth ÷ half
its width)²), and gets back from the sides what the ground reflects of the rest; the ruts of wheels too (`Press`). **By eye:** the
outline of the sole, its lugs and its rim (`Sole` in `Ruts.shader`). Picture only.
Pressed ground has one shape, so it shows one print, the last: the newest is drawn first and closes its spot to older ones of its kind
(boots and wheels each have a stencil bit). Drawn over each other their shade multiplies: a print set down 60 times on one spot had
black shade and 21 times the light of the ground on its lit side. A boot that comes down in its own print, to within 3 cm, leaves no
second one (`FieldEffects.Bootprint`).

For a patch of width w and length l, set b = min(w,l). Invert the pressure curve
p = (kc/b + kφ) zⁿ for depth z. See [Kim et al., Eq. 1](https://pmc.ncbi.nlm.nih.gov/articles/PMC7926565/)
and [Shibly, table 1](https://www.jamris.org/index.php/JAMRIS/article/download/449/449/449#page=2)
for soil parameters. Integrating the pressure over depth for the two fresh strips
gives 2 w p z/(n + 1) of compaction resistance. Following axles share those strips.
This omits tyre losses, slip and displacement ahead of the wheel.
See [Wong, NTVPM-85, p. 24](https://publications.gc.ca/collections/collection_2023/rddc-drdc/DR52-4-10-1991-eng.pdf#page=24).

The ground survey supplies the same metre cells for driving and visible tracks.
Bridges, Foundry roads and its paved yards and squares are rigid. On Red Salt,
roads and firm ground use packed earth, with loose sand only on dune ridges and
drifts. On Foundry, ploughed strips get a separate sample. Drilled stubble and
turf keep the firmer field soil. The choice of which sample represents each
surface is **by eye**, including Lete sand for packed earth.

For ploughed ground use Rubicon sandy loam at 43% moisture from
[Wong, Theory of Ground Vehicles, table 2.3](https://courses.minia.edu.eg/Attach/9775Theory%20of%20Ground%20Vehicles%20-%20J.%20Y.%20Wong%203rd%20Ed.pdf#page=167),
also listed in [NASA/TM-20250006958, table 1](https://aschepelmann.github.io/papers/NASATM2025.pdf#page=12).
In metres and kN, n = 0.66, kc = 6.9 and kφ = 752. Cohesion is 3.7 kPa and the
friction angle is 29.8°. With a 0.635 m shoe at 110.54 kPa, an Abrams sinks
about 54 mm under load, compared with 14 mm on turf. The tyre footprint uses
the loose-ground estimate above. No measurement here establishes how much rut
remains after unloading or how fast repeated passes compact the soil.

Divide the shear limit by the normal load to get grip. On soil this is
tan(φ) + c / p for cohesion c and loaded pressure p in kPa
([Wong, §2.5, p. 157](https://courses.minia.edu.eg/Attach/9775Theory%20of%20Ground%20Vehicles%20-%20J.%20Y.%20Wong%203rd%20Ed.pdf#page=188)).
For dry pavement use 0.8, the low end of the 0.8–0.9 peak for tyres in
[Wong, table 1.2, reproduced on p. 101](https://repositorio.ucsm.edu.pe/server/api/core/bitstreams/3f3bf9e3-6956-49bd-afb0-0da9b97c07ef/content#page=101).
Rubber track pads use that tyre value as a proxy. This is an upper bound on
steady grip, not a measured impulse response for a tank.

Each sample also carries its silt, for the dust that wheels and tracks raise. Packed earth
has 8.4% (a haul road) and sand 4.8% (a sand and gravel yard), both from
[AP-42, table 13.2.2-1](https://www.epa.gov/sites/default/files/2020-10/documents/13.2.2_unpaved_roads.pdf#page=3). Turf and ploughed ground have 11%, a dirt road in
[WRAP, table 6-2](https://default.sfplanning.org/temp/Air%20Quality%20For%20EP%20and%20Consultants/Air%20Quality%20References/WRAP%202006.pdf#page=90). On a street lie 9.7 g/m², the mean of 48 samples from
the roads of nine iron and steel works in [AP-42, table 13.2.1-3](https://www.epa.gov/sites/default/files/2020-10/documents/13.2.1_paved_roads.pdf#page=10): lorries drag earth onto them all day,
as an army does in a town. On a bridge lie 0.6, the value for a public street with fewer than 500 vehicles a day in
[table 13.2.1-2](https://www.epa.gov/sites/default/files/2020-10/documents/13.2.1_paved_roads.pdf#page=8).
Which road stands in for which ground is **by eye**.

## Strain from small arms

Miss distance, body height and time are all 1 : 1. Only the range of the shot is compressed.
The simulation measures the shortest distance `d` in metres from the actual flight segment to
the head or firing port. Walls, floors and the end of the flight still matter. The intended
target and a bystander use the same rule. A machine gun adds more passes.

**Crew reports**

A hull strike or an unobstructed pass within `PassRadius` starts a local crew warning
on that tick. Crews and infantry share `Person.PressureMemory`. The command post learns through the next delivered report.
A crew gives a direction only from its own recent sighting of the attacker
firing or a witnessed attack by that contact. A radio contact alone gives no
direction. Crews keep their existing shelter time and gain no infantry strain.

For the first 40 Town Control starts, `a85303f1e` reproduced the saved
`82fb8af0c` results. In 960 matched games (20001–20960), wins per 480
went from 236 to 222 for the U.S., 275 to 279 for Russia, 281 to 286 for
China and 168 to 173 for the Rebels. Paired changes in percentage points
were −2.9 ± 2.0, +0.8 ± 2.0, +1.0 ± 2.2 and +1.0 ± 2.1 respectively.
Against the reference on 120 mirrored openings, the score margin changed
from +49 ± 42 to +67 ± 39 points. The paired difference was +18 ± 19
(one standard error over ordered army pairs and maps).

**Conquest handover**

On Foundry from the southwest, seeds 1 and 5 lost the turning squad during
the approach. The commander still had a reserve. Assigning it restarted the
turn, ordering support back to assembly while the reserve was under fire.
The new pairing keeps the current leg and clock. Only a new manoeuvre starts
the route again. The same two headquarters fell at 19.28 and 17.80 minutes.
The crew warning still stops repairs under fire.

With a passive defender, play seeds 0–31 from each corner on each map.
The 25-minute limit and all requirements for the flank are unchanged.

| Version | Misses in 128 starts | Foundry southwest seeds | Paired change from base (percentage points ± SE) |
| --- | ---: | --- | ---: |
| Original | 2 | 19, 20 | — |
| Crew warnings | 3 | 1, 5, 20 | +0.78 ± 1.36 |
| Warnings and handover | 1 | 20 | −0.78 ± 0.78 |

All other corners passed every start. Against the reference, 120 mirrored
Conquest openings on each build gave 16 wins, 1 loss and 223 unfinished on
`a85303f1e`, then 19 wins, no losses and 221 unfinished. At the 24-minute
cutoff the change in wins less losses was +1.7 ± 1.4 percentage points.
Most games had yet to decide a winner.

**Measured offsets**

[Daniau 2019, pp. 77–78, fig. 49](https://www.researchgate.net/profile/Emeric_Daniau/publication/335004124_Towards_a_600_m_lightweight_General_Purpose_Cartridge_v2019_Full_Paper/links/5d49c96ba6fdcc370a80d74a/Towards-a-600-m-lightweight-General-Purpose-Cartridge-v2019-Full-Paper.pdf#page=77)
summarises US Army CDEC experiments. Reported 50% response distances D are approximately 3 m
for 5.56 mm and 6 m for 7.62 mm. The simple curve `D/(D+d)` gives 90% at 0.33 and 0.67 m,
against the reported <0.5 and about 0.7 m. These are statistical estimates from coarse offsets.
`PassWeight` uses the smaller D for all small arms and normalises the excess above half response.
A pass at 1, 2 or 3 m contributes 100%, 40% or 0% in the distance check. The crack uses the same weight.

**Timing**

[Storr 2009, p. 45](https://web.archive.org/web/2012id_/http://www.rusi.org/downloads/assets/Real_Role_of_Small_Arms_RDS_Summer_09.pdf#page=2)
estimates 3–5 passes within roughly a metre of the target outline in as many seconds to put
someone down, then one every 3 seconds to keep them down. This is field judgement.
`OpeningSeconds` takes the midpoint. `Capacity` includes the refresh interval. At the reference
cadence each pass offsets recovery and builds pressure. `AddStrain` credits the triggering
pass toward the hold. `HeldDown` uses separate pin and release levels. The linear recovery
in `RecoverStrain` and the time to rise after fire stops are modelling choices.

A squad waiting to advance applies the same law to its outgoing lines of fire at the
windows and trench positions on its map. It counts support once in position, plus its
own fire if it will advance in bounds. It uses the same majority rule as a roll call.
At least half the reported defenders facing the approach must be down by this estimate.
Without such a report the squad allows one opening burst. These decisions use neither
hidden occupants nor their injuries.

The covering squads share out their fire by the same estimate. A round goes to whoever is down and
has lost as much as it adds (one close pass every 3 s keeps a man down, more is wasted), then to whoever is
nearest to going down. At a trench it goes to the head of a man standing in it, which shows over the near bank also
from the side. Before, everybody changed place every two seconds and asked to see the ground there: with the
same 255 or so rounds in 45 s six riflemen 95 m away kept 1.9 of 6 men down from the front and none from
the side, now 4.4 and 4.8 (32 staged trenches each).

We kept the half rule. In 96 paired orders per target across both sides, leaving at the lowest predicted loss (`8ba52431b`) put more runners out of action on the way in, by 0.48 ± 0.23 per house order and 0.38 ± 0.11 per trench order (mean difference ± standard error by seed, including cancelled orders). The squads took 52 houses instead of 58 and 15 trenches instead of 14.

**Posture and cover**

`ExposedShare` uses collision heights and applies screening once. A near miss asks for the posture the body is in (`Person.Shape`), not the one he wants: he counts as upright until he lies. `Startle` uses a screened
pass and `Pressure` a standing pass. `Composure` and `RestThreshold` adjust for temperament,
experience, fatigue and injury. These are game assumptions. Blast entries and their attenuation stay unchanged.

**Aim**

[Nieuwenhuys 2012, p. 50, table 3.1](https://research.vu.nl/files/42215359/chapter%2003%20%28section%20A%29%20-%20effects%20of%20anxiety%20on%20handgun%20shooting%20behavior%20of%20police%20officers%27.pdf)
reports 70.36% and 47.63% hits under low and high anxiety in seven police handgun shooters
([alternate copy, PDF p. 7](https://research.vu.nl/ws/portalfiles/portal/42215359/chapter%2003%20%28section%20A%29%20-%20effects%20of%20anxiety%20on%20handgun%20shooting%20behavior%20of%20police%20officers_.pdf#page=7)).
`AimUnderPressure` infers the ratio of angular standard deviations from the two hit fractions
for a centred circular pattern on a fixed target. Linear interpolation and applying this small
handgun study to infantry are assumptions.

**Checks on the isolated change** (`d8b82e639` to `5266bf174`, before the new shot pattern)

The old normal pass added 0.116 with
a 4 m cutoff and separate bonuses for the gun, order and target. Recovery was 0.18 per second,
with pin and release at 0.70 and 0.50. The table uses 48 matching attacks per row on six houses,
from 60 m with a supporting squad, alternating sides. The 2 and 4 s trials vary only the refill
while already pinned, keeping the same cap and onset. Errors are one standard error across starts.

| Rules | Defender seconds pinned, summed | Seconds per episode | Closest to door (m) | Dead attackers | Dead defenders | Taken |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Previous | 114.9 ± 8.1 | 10.6 ± 0.7 | 5.70 ± 1.63 | 0.77 ± 0.19 | 1.50 ± 0.22 | 29/48 |
| 2 s | 95.4 ± 6.4 | 9.1 ± 0.6 | 1.90 ± 0.81 | 1.00 ± 0.22 | 1.52 ± 0.19 | 32/48 |
| 3 s | 100.2 ± 6.6 | 11.1 ± 0.8 | 2.11 ± 0.81 | 0.96 ± 0.28 | 1.62 ± 0.19 | 37/48 |
| 4 s | 108.2 ± 6.5 | 12.6 ± 1.0 | 1.91 ± 0.82 | 0.73 ± 0.20 | 1.94 ± 0.21 | 39/48 |

Each attack contributes its mean observed episode length, including episodes cut short by
a casualty or the end of the run. With the 3 s refill, the nearest runner got 3.59 ± 1.64 m
closer than before. Removing the supporting squad entirely yielded 0/48 captures under both rules.

In a separate check the game fired for 30 s from cover with every round following the same
close path. With 12 starts per side across four armies, rifles sent 30.6 ± 0.3 rounds past
the target and machine guns 86.2 ± 0.5. A prone target spent 0 and 26.3 ± 0.3 s pinned.
The standing target spent 28.6 ± 0.2 and 29.3 ± 0.2 s pinned. These isolate cadence from accuracy.
With the same miss, `BehaviorChecks` also requires the same dose regardless of weapon or order.

With both seats and maps on 60 seeds from 31000 (240 town games per version at 2,400),
combined points changed by +42.7 ± 32.5, deaths by +0.59 ± 1.12 and minutes by +0.40 ± 0.26.
Errors use the paired difference within each seed. In this comparison the old hit roll uses
the inverse square of the spread ratio. The shot pattern applies the ratio directly to spread.

In 80 matched games across Foundry and Red Salt (seeds 9001–9040), total points after
12 minutes changed by −78.7 ± 31.4 and deaths by +0.5 ± 0.6. On 40 starts per map from
7001, Holdout attackers won 37/80 (46 ± 6%) and Breakthrough attackers 30/80 (38 ± 5%).
Breakthrough was already below the 40% target and remained there. With both seats and maps on
10 other seeds (31000–31009), Holdout went from 22/40 to 14/40 and Breakthrough from 18/40
to 15/40. The paired changes were −20 ± 12 and −8 ± 13 percentage points by seed.

## Attack on a trench

No published success rate fits this. The rule is judged by staged fights on flat ground, never by a single one.
One rifle squad holds 20 m of trench. Six riflemen wait 55 m off behind sandbags, 11 m to one side. Covering squads of
six lie behind bags of their own, 95 m from the trench. All sixteen pairs of armies take turns, from both ends of the map,
144 fights a row (`5a7689d07`). It is won with at least two of them fit at the trench and fewer than two defenders left.

| Attack | Won out of 24 | Aim |
| --- | ---: | ---: |
| One squad alone | 0 | at most 2 |
| Cover from straight behind | 12.7 ± 1.0 | 8–12 |
| Cover from 65° to the side | 17.0 ± 0.9 | 14–18 |
| The same, and a second squad beside the first that goes in after it | 19.5 ± 0.8 | 18–21 |
| Two squads side by side, the covering one goes where the plan sends it | 16.3 ± 0.9 | |
| Three squads, the same | 20.3 ± 0.7 | |
| Two squads from 100 m out | 11.0 ± 1.0 | |

In these 1,008 fights nobody was hit by his own side and nobody got up before the bang.

**What the covering fire costs.** On the same starts, let the covering squad stand there without the word to keep the trench
under fire. From the side it then fires 8 rounds instead of 166 and the trench is never taken. With the order 0.63 ± 0.15 fewer
men are down at the end, **250 rounds for each of them** (200 to 330 within one error). From straight behind it is 98 rounds
instead of 12 and 0.19 ± 0.15 men, because the fire has to lift as soon as our own people are within 20 m of its line.
`SupportFrom` counts a squad that is already set up behind the run at 7.4 against 10 beside it, the ratio of the two rows
(12.6 of 24 over 336 fights when it was set).

**Where they go to ground.** `TrenchLine.Halt`: as far back as the outermost of six in line, 3 m apart, can still throw at
whoever was reported at the way in: √(24² − (3 × 3 + 1.5)²) = 21.6 m. 24 m is the longest throw, 1.5 m half the step
between two places of the trench.

**Where they start from.** 45 m if they can, up to 75. Between 30 and 60 m no distance beats another by more than the error,
±1 each, and from farther out it gets worse. Seconds until the fight is over.

| Start | Side | Two squads | Behind | Seconds |
| --- | ---: | ---: | ---: | ---: |
| 30 m | 15.8 | 19.8 | 10.2 | 48 |
| 45 m | 17.0 | 19.5 | 12.7 | 40 |
| 60 m | 16.2 | 20.5 | 14.5 | 34 |
| 75 m, up to 95 | 12.0 | 20.3 | 6.5 | 45 |

**Who goes.** A wounded man walks, and the others of his half used to wait for him in the open. Now he stays where the word
reaches him, leads nobody and comes up once the place is taken. In 576 attacks (side, behind and both kinds with a free covering
squad or a second one, 144 each) one in four gets up for the last run with somebody wounded:

| Wounded in the squad | Taken before (`a08450793`) | Now |
| --- | ---: | ---: |
| None | 66 ± 2% | 74 ± 2% |
| One | 44 ± 4% | 59 ± 4% |
| Two or more | 6 ± 6% | 50 ± 9% |

The same goes for houses. On 288 paired starts against `2dcdc0ccd` 125 were taken instead of 89 (+12.5 ± 2.9 points).

## Storming a house

No published success rate was used. The law gives the player's odds before the order, from what his side has reported.
It doesn't decide the fight.

**At the door.** The fire at the windows decides who gets in, and everybody bears on everybody:

    ours   = .3 × runners + cover
    weight = ours² × (1 with three grenades or more between them, else .76)
    chance = .82 × weight / (weight + 5.9 × theirs²)

`cover` is every fit man of the covering squads plus `StormFire(hull)` for each covering vehicle. `theirs` is everybody
expected inside plus `StormFire(hull)` for each reported enemy vehicle that has the door in its sights. Whoever has seen one man
of a squad reckons with the whole squad. Enemy rifles outside don't count at the door. The ceiling of .82 stands for the storms
that are called off whoever comes, about one in five.

**What a vehicle counts for, in men.** Every machine gun with a crew place counts at its steady suppressing rate against a
rifle's 45 rounds a minute: 100/45 = 2.2 for a medium gun and 64/45 = 1.4 for a heavy one. Left free, the fit gave these guns a
factor of 1.02, so they carry none. An autocannon counts 5.1. A gun with a reload counts 1.26 for each round a minute.

| Vehicle | Counts as |
| --- | ---: |
| Abrams, 9.2 rounds a minute and three machine guns | 17.5 |
| ZTZ-99A, 9 rounds a minute and two | 15.0 |
| T-90M, 7 rounds a minute and two | 12.5 |
| T-62, 4 rounds a minute and two | 8.7 |
| Any of the four IFVs, autocannon and one medium gun | 7.3 |
| Carrier with a heavy machine gun | 1.4 |

**From the roof.** They come down the stairs one behind the other, so only their number counts, while everybody below can fire:

    chance = ours / (ours + k × theirs²),  k = .77 with three grenades or more, else 1.8

`ours` is the squads on the ropes. Everybody known to have the roof in his sights counts among theirs, a rifle as one man.

**Fewer than three.** `StormSquad` = 3. Two men won 52 % of their drops against one where an earlier fit promised 68 %, so the
panel gives no odds below three.

**What it says for six runners with grenades:**

| Cover | 2 inside | 4 inside | 6 inside |
| --- | ---: | ---: | ---: |
| Nobody | 10% | 3% | 1% |
| One rifle squad | 59% | 32% | 18% |
| An IFV | 64% | 38% | 23% |
| An Abrams | 77% | 65% | 52% |
| No cover, by the roof | 66% | 33% | 18% |

**How the door was measured.** Staged storms on Foundry and Red Salt: six runners of one army, U.S. riflemen inside, two, four
or six of them left, from in front of the house and from farther off, with every kind of cover. The fit used 4,412 storms of
55 houses. The other set has 3,073 storms of 44 houses. Four of those were in the fit too, so the table leaves them out:
2,697 storms of 40 houses. Errors are one standard error, clustered by house.

| Fifth of the promise | Promised | Taken | Off, points |
| --- | ---: | ---: | ---: |
| Lowest | 8.2% | 5.0% | −3.2 ± 1.4 |
| Second | 26.5% | 21.9% | −4.6 ± 3.3 |
| Third | 42.4% | 36.9% | −5.5 ± 5.1 |
| Fourth | 57.8% | 58.1% | +0.3 ± 3.9 |
| Highest | 71.5% | 67.4% | −4.0 ± 3.7 |
| All | 41.3% | 37.9% | −3.4 ± 2.9 |

The mean squared error of the promise is .182, against .236 for always saying the average of the fit. With the four houses left
in it is 41.6 % promised and 39.0 % taken (−2.5 ± 2.6), every fifth within 4.1 points.

A later set of 730 storms took the number straight from the panel, also with an enemy vehicle at the door. None of its
32 houses was in the fit: 23.4 % promised, 27.4 % taken (+4.0 ± 3.0). One fifth was off by +12.2 ± 5.3.

Without grenades a squad took 4.6 ± 1.9 points fewer houses in 496 pairs. That gives the .76. For an enemy vehicle at the door
half of the 16 houses were in the fit, 175 or 176 storms a row:

| At the door | Promised | Taken |
| --- | ---: | ---: |
| Nobody | 61.8% | 66.3% |
| Abrams | 9.5% | 19.4% |
| Bradley | 25.9% | 26.9% |
| Carrier with a heavy machine gun | 52.9% | 59.7% |

**How the roof was measured.** 3,200 drops on 20 houses, U.S. against Russia, squads of six, five, four and three against one
to four, 160 a row. `k` was fitted to the squads of six. The seven rows of five men, or of four without grenades, were
predicted before they were run. Five came out within two standard errors and two just outside (+5.8 and +8.1 points).
Three men against one is the worst row: 80 % promised, 68 % taken.

**Where it is wrong.**

- It doesn't know how far the squad has to come. On the 40 houses it promises 9.5 ± 3.4 points too much from far off and
  2.7 ± 3.5 too little from the front.
- A tank covering alone does worse than promised there, by 12.1 ± 5.6 points. In the 730 later storms it doesn't (30 % promised, 31 % taken).
- An IFV covering from the front does better in the later set: 21 % promised, 45 % taken (62 storms).

**Not measured.** Defenders other than U.S. riflemen. Runners at the door in squads smaller than six: the fit has none, the
other set 29 storms. More than one squad by the roof. An enemy vehicle in sight of the roof under the present weights.
Mortar carriers and other guns with a reload that aren't tanks: they follow the tank gun's line.

The storms were fought on `15c56d05d4`, those with a heavy machine gun carrier on `37a33924a2`, the drops on earlier builds. They have not been fought again
on `76ba46559f`.

## Where a direct round lands

For an area A in square metres, use a circle of equal area with r² = A/π. For independent normal
errors with variance v per axis, P(hit) = 1 − exp(−r²/(2v)). A miss has radius
√(r² − 2v log(1 − U)) at uniform azimuth, where U is uniform on [0,1).
See [Hajek, 2021, example 4.7.6 and p. 244](https://courses.grainger.illinois.edu/ece313/fa2020/probabilityAug21.pdf#page=250).
The intended contact is still subject to cover, interception and travel. A miss continues along the ray
past a person. The vehicle path clears the actual plate envelope, so the final impact can differ from
the sample on the target plane. Guided rounds keep tracking and test reliability at contact.

On a successful Trophy stop, `Skirmish.InterceptMissile` measures the [offset](#scales) along
the map projection of the incoming path. `ShotPath.Clock` and `At` place the burst on the original
arc within the last tick of travel. The previous 2 m offset followed a straight line back to the muzzle.
The protected hull reports the tick and the bearing towards the missile separately from damage.
`CrewChecks.Protection` checks the stop, a hit during cooldown and the next stop after recovery.

* `Laws.Kilometres` converts map metres once. At k km one mrad gives k metres. Sum independent
  variances. The target area comes from the body, firing opening or hull and turret projected across the
  shot. A standing front is 0.745 m². The U.S. tank bow with turret forward is 6.179 m².
* [U.S. Army CPE AE, 2026, MAS-30, MAS-55 and MAS-72](https://www.cpeae.army.mil/Portals/94/Documents/CPE%20AE%202026%20Portfolio%20Book.pdf?ver=SA829tR9SEam8Luq_HuKUQ%3D%3D)
  gives M855 SD ≤6.8 in at 600 yd, M80 mean radius ≤7.5 in at 600 yd and M792 typical dispersion
  0.50 × 0.50 mil. Convert mean radius to SD by multiplying by √(2/π). These are class proxies.
  [Held, 1995, p. 44](https://www.benning.army.mil/Armor/eARMOR/content/issues/1995/MAY_JUN/ArmorMayJune1995web.pdf#page=46)
  illustrates **total** tank system error of 0.5 mil per axis. The autocannon uses that aiming proxy
  plus its own dispersion. A mounted belt uses the belt and hold proxies.
* [Robert Radcliffe, NDIA Small Arms Symposium, 20 May 2008, slide 6](https://ndia.dtic.mil/wp-content/uploads/2008/Intl/Radcliffe.pdf#page=6)
  plots six stress markers. Read them to the nearest percentage point. For a settled rifle with
  iron sights, [`Variance`](../Assets/Scripts/Simulation/Laws.Fire.cs) combines ammunition, bearing and aim variance.
  Holding the round and standing area fixed, minimise the unweighted sum of squared errors in
  hit probability. The extra position estimate in the old bearing term
  `1/(1/b² + k²/l²)` fitted best at zero precision `1/l²`. Drop that term and keep just `b²`.
  `Hold` and `Bearing` are jointly fitted variances in mrad². The plot cannot
  identify independent physiological components. The baseline already includes combat stress.
  Additional strain models departures from that reference.
  The uncertainty across one body gap uses the variance of two independent uniform positions.
  When the visible patch is smaller, limit the initial aim error to the variance of a
  uniform point on the disk. Its mean squared radius is r²/2, half on each axis, or A/(4π).
  This modelling choice keeps a hidden torso from setting the error for a visible head.
* The game treats one, two or three supports as independent rests. Fatigue and strain widen two equal
  components of hold, a proxy for breathing and pulse. They are not measured physiological traces.
  `SettledAim` measures settling time in contact intervals. The target's motion across the line adds the
  variance of a position update uniformly late by up to one interval, shared across two axes. The shooter's own motion isn't
  in it: a crew knows its own way, and what moving costs the aim is the factor for its speed. At rated speed that
  doubles aiming variance. Until 28 December 2026 the own motion counted a second time as doubt about the target, 4.9 m
  for a gunship flying past at 40 m/s. [Repeated kick](#later-rounds-in-a-burst) accumulates in angle.
  [USMC Basic School, B3N0511XQ-DM, p. 4, undated](https://www.trngcmd.marines.mil/Portals/207/Docs/TBS/B3N0511XQ-DM%20Machine%20Gun%20Employment.pdf?ver=mNFodws5xBz222ARcAbZgQ%3D%3D#page=4)
  describes a 2 mil M240B cone. Using half its width for kick is an assumption.
* The optical term uses [one arcminute, Fraknoi et al., 2016, exercise 19.36](https://openstax.org/books/astronomy/pages/19-figuring-for-yourself).
  The high setting [8×, Rivista Militare 4, 2022, p. 91](https://www.esercito.difesa.it/assets/allegati/rm-4-2022.2026.02.02.16.10.49.577.pdf#page=91)
  and [3×, Modern Firearms, QBZ-191, undated](https://modernfirearms.net/en/assault-rifles/china-assault-rifles/qbz-191-2/)
  are representative. Marksmen use 8× on the bearing estimate. No magnification changes ammunition.
  [Von Wahlde & Metz, ARL-TR-2065, 1999, pp. 15–16, table 4](https://www.landsurvival.com/MANUALS/SniperWeaponFireControlErrorBudgetAnalysis.pdf#page=25)
  assume a highly trained marksman with a known range and almost unlimited time under benign conditions,
  so the game retains the stress fit with support and scope corrections for short combat exposures.
* For unguided launchers, fit angular variance `47 + 330k²` in mrad² to the moving panel example in
  [Army Research Institute, 1976, p. 163, notes 57–58](https://www.govinfo.gov/content/pkg/GOVPUB-D101-PURL-gpo191452/pdf/GOVPUB-D101-PURL-gpo191452.pdf#page=170).
  At 100, 200, 300 and 500 m the RPG-7 estimates for a 2.3 × 4.5 m target at 9 mph are 96%, 51%,
  22% and under 5%. The fit includes that test motion. Additional motion in play uses the observed
  change across the sight. The source does not separate round and operator error.

### Six stress markers

Percent before obstruction. The rifle uses a settled standing front, iron sights and no extra strain.
The six estimates round to all six chart markers. Their root mean square error is 0.20 percentage
points. Fixing hold at the previous 1.4 mrad and refitting only the other terms gives 0.92 points.

| Reference metres | 100 | 200 | 300 | 400 | 500 | 600 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Radcliffe stress line, approximate | 50 | 18 | 8 | 5 | 3 | 2 |
| Rifle, previous | 41.64 | 17.81 | 10.35 | 7.43 | 5.92 | 4.96 |
| Rifle, refitted | 50.01 | 17.84 | 8.36 | 4.79 | 3.10 | 2.16 |
| Rifle, refitted under full additional strain | 34.26 | 9.95 | 4.55 | 2.59 | 1.66 | 1.16 |
| Supported belt, first, previous → refitted | 41.67 → 50.05 | 18.36 → 20.91 | 11.55 → 10.04 | 8.58 → 5.78 | 7.09 → 3.74 | 6.20 → 2.61 |
| Supported belt, third, previous → refitted before the burst change | 19.37 → 21.05 | 11.67 → 12.66 | 8.10 → 7.33 | 6.20 → 4.59 | 5.11 → 3.10 | 4.38 → 2.22 |

At 80 map metres, 16,384 opening shots by a standing marksman hit 2,500 times with only the
minimum aim and 3,719 after 36 steady ticks. The pattern then predicted 2,558 and 3,836, and
with today's figures it predicts about 2,630 and 3,940. The check (`InfantryBursts`) works its own prediction out, starts facing the target, verifies the time spent aiming and allows three binomial standard errors
for each count. The settled shot also has to meet the existing 20–33% band.

Applying the same hold to a mounted belt aimed at an exposed chest changes its first shot at
400, 1,000 and 2,000 m from 13.55, 2.30 and 0.58% to 7.17, 1.18 and 0.30%. The tank gun,
autocannon and launcher use their own input data and kept their curves.

### Later rounds in a burst

The old pattern added `0.69²/3 = 0.1587 m²` per axis for every previous round, even
at zero distance with both people stationary. There was no observation behind that
extra displacement. Each shot already uses the visible disk and relative movement.
Keep just the angular contribution `(n k)² × kick² / supports`, with n the effective
number of previous rounds and k the distance in kilometres. The game uses the fitted
hold for a rifle and the 1 mrad proxy above for a belt. These are assumptions about
follow-up shots. The six stress points constrain only the opening shot.

Settled chance in percent before obstruction, from `Laws.Variance` and `Laws.Pattern`.
The first row faces a prone target at 0.9 game metres. The others face a standing target.
The rifle has one support and the belt has three. First rounds are unchanged.

| Reference metres | Rifle second, old → new | Rifle third | Belt second | Belt third |
| --- | ---: | ---: | ---: | ---: |
| 3.6 | 20.83 → 86.22 | 11.67 → 86.02 | 20.83 → 86.28 | 11.67 → 86.26 |
| 100 | 27.49 → 43.13 | 16.80 → 30.39 | 29.97 → 49.38 | 21.05 → 47.48 |
| 200 | 12.11 → 14.45 | 7.38 → 9.20 | 16.06 → 20.43 | 12.66 → 19.12 |
| 300 | 6.15 → 6.70 | 3.77 → 4.20 | 8.66 → 9.79 | 7.33 → 9.11 |
| 600 | 1.68 → 1.72 | 1.04 → 1.07 | 2.46 → 2.54 | 2.22 → 2.36 |

In 48 paired trench attacks with covering fire from the side (starts 1–48, both
seats, mixed armies), count aimed rounds actually fired at prone people within 1.5 m.
Credit only a hit on the intended person in `Shoot`. Second and later rounds hit
22/372 → 101/109 (+86.7 ± 3.4 percentage points, paired jackknife by fight).
Only two fourth or later rounds remained. Attackers won 20 → 32 fights (+12 ± 4.2).
These are different shot populations. Both builds used the trench trial on `897fb679b`
with the same covering-fire changes (Assault blob `39f1954e9`, Suppress `88d9cc30c`).

**Vehicle belts.** `Laws.Variance` used the 1.977 mrad rifle hold for both the opening
aim and the climb of a mounted gun. Keep that hold for aim. For climb use the same
**estimated** 1 mrad per round as a foot belt before its posture correction. The six
rifle points give no measurement of mount climb. `Laws.RecoilVelocity` describes the
whole vehicle. The game lacks the mount's moment of inertia and return to aim between
rounds, so its angular error cannot be recovered from hull mass and impulse.

Expected hits per 100 rounds in settled bursts before obstruction, old → new. The
Abrams fires seven rounds coaxially and eight from the roof at a standing man.
The MaxxPro's eight-round main gun sees 0.2616 m² of crew on a front-facing MT-LB.
A closed Bradley offers no target to these belts at any range. The Abrams secondary
stations skip armoured vehicles even with exposed crew. The last two columns give
the lateral margin on **each side** of the infantry sight line at the target in map
metres, from `FriendlyNearLane` on the last round. The body itself is additional.

| Reference m | Coax, man | Roof, man | MaxxPro, MT-LB crew | Coax margin | Roof margin |
| --- | ---: | ---: | ---: | ---: | ---: |
| 100 | 39.90 → 60.98 | 35.65 → 55.86 | 18.75 → 29.89 | 1.70 → 0.89 | 1.98 → 1.03 |
| 200 | 16.34 → 25.62 | 14.48 → 23.10 | 5.87 → 9.36 | 3.40 → 1.79 | 3.95 → 2.06 |
| 400 | 4.84 → 7.60 | 4.28 → 6.82 | 1.56 → 2.49 | 6.80 → 3.58 | 7.91 → 4.12 |
| 800 | 1.27 → 1.99 | 1.12 → 1.78 | 0.40 → 0.63 | 13.61 → 7.15 | 15.82 → 8.24 |

At 400 m the opening chance on the standing man stays 16.97%. The coaxial gun's
sustained rate of hits rises from 0.081 to 0.127 per second. No firing interval changed.

**Opening burst check.** Start with probability U = 1 of being unhurt and W = 0 of
having a single light wound. For each round use hit probability p from the shared
pattern and severe wound probability s from the cartridge and exposed body part.
One severe wound or any second wound stops the target. Update W first, while U
still holds the previous value.

```
W ← W (1 − p) + U p (1 − s)
U ← U (1 − p)
hit = 1 − U
stopped = 1 − U − W
```

The check predicts the entire string before firing, with a fixed pose and no time
between shots. For each probability q the measured share in N = 16,384 trials must
lie within `3 √(q (1 − q) / N)` on either side. This replaces the old two-thirds
stopping ceiling, which even the previous pattern exceeded at 11,133/16,384.

| Shooter and map distance | Expected hit | Observed hit | Expected stop | Observed stop |
| --- | ---: | ---: | ---: | ---: |
| Rifle, 48 m | 11.638% | 1,909 | 1.149% | 186 |
| Machine gun, 5 m | 99.996% | 16,383 | 99.916% | 16,370 |

**Ten seconds of contact.** On flat open ground in `5683d4ad0`, order six riflemen
to walk forward. Once their leader is moving, place one gunner facing the squad at
the stated distance from the leader. He has only the gun. The squad returns fire
normally. Count men dead or unable to fight after 200 ticks. Play 12 starts in both
seats for each of the 12 ordered army pairs per distance. Errors are one standard
error of the paired changes across those army pairs.

| Map metres | Out of action per six, old → new | Change | Dead per six, old → new |
| --- | ---: | ---: | ---: |
| 10 | 0.55 → 0.88 | +0.33 ± 0.03 | 0.16 → 0.17 |
| 25 | 1.01 → 1.59 | +0.58 ± 0.07 | 0.22 → 0.30 |
| 50 | 0.70 → 1.00 | +0.30 ± 0.06 | 0.15 → 0.21 |

No squad lost all six in 864 paired starts. At 25 m six squads lost five men with
the new pattern, up from one. At 10 m only one of the 288 gunners remained able to
fight after ten seconds with the new pattern.

### Crew response to a passing round

Before pressure can turn anyone toward the sound, `NoticeFire` checks whether the infantryman
aimed at can see and engage the shooter. For 1.2 s a rifleman weights that attacker's squared
distance by .45 even on a miss. If someone else takes the round and sees the shooter, that
witness takes priority. A missed vehicle gets no such warning from being aimed at.

Only an actual vehicle contact or a clear pass
inside the same `Laws.PassRadius` as infantry interrupts a handover and makes the crew duck.
Use `Laws.MissSquared` on the segment reached this tick and the vehicle's aim point. Check cover
on the shortest line. Flying rounds update at closest approach, instant shots at resolution.
The existing ten-second quiet period starts then. The crew firing its own gun still pauses supply
at departure. A shot stopped by a building left the protected tank's 45-second handover intact.
The truck beside a 120 m crossing reacted on tick two of five.

### What a crew does under fire

`Reaction.cs`, the same for a player and the computer. Nothing here is a new range, time or strength:

| What | Rule | Where it comes from |
| --- | --- | --- |
| Where it came from | Whoever aboard sees the shooter fire knows the place. Otherwise a hit gives the struck face (front, rear, left or right, so ±45°) and a near miss gives nothing | `Shot.ArmorFace`, the witnessed `Sighting` |
| Why not by ear | A crew hears its own engine at one metre: 101 dBA driving in an MRAP, 107 in a tank (`Laws.EngineDb`). A rifle gives 98 dBA over 40 real metres, that is 10 on the map, and 90 over 100 (`Laws.Loudness`, 1.7 g of powder). It would have to be 3 dB louder than the engine. **Left out:** with the engine idling, an MRAP crew could hear one within about 20 m on the map | [Hearing](#hearing) |
| How long the search for the shooter lasts | Once a muzzle flash has been seen the search is over and only the reaction is left. The same for a soldier who sees who shot at him | `Laws.SimpleReaction`, `Person.FlashTicks` |
| What it fires at with nobody in sight | The house on that side with the most men reported in it, and with none reported the one with the most windows looking at the vehicle. Bursts at the steady rate, and a third of the ammunition stays | `LikelyPlace`, `AreaFire.Reserve` |
| What a squad keeps when it fires at a place | A third of its full load, for the enemies it sees. On foot and from a vehicle alike, whether the player ordered it or they chose it themselves. Nobody below that joins in, and the squad says so. **By choice:** the third | `AreaFire.Reserve` |
| Firing faster | The shortest gap the weapon and the range allow: the rapid rate, and close up, where he would empty the magazine anyway, he still does, with the same climb | `Person.SelectFire`, `Person.Cycle` |
| An enemy pointed out by the player | No search, only the reaction: whoever is told where he is looks there. An enemy on foot within range is fired at before anyone goes for cover, until rounds come in | `Person.Acquire`, `Person.FiresFirst` |
| A gun truck sent to attack | Stops at its firing place as it came if it has the target in the sight, because the gun turns on its mount. Without a view it brings its front round. Who can't fire says why | `Person.TravelStep`, `Skirmish.CloseIn` |
| When it leaves its place | On its way it drives through a lane where nothing can hurt the hull. Standing, it stays only as long as it fires: with no round out of any of its guns in the 4 s of one opening burst it goes where it has a mark and no launcher sees it, or else out of sight. A gunner without a roof over his head leaves after one such exchange, sooner when his gun falls silent | `Laws.OpeningSeconds`, `Person.LastFired`, `Skirmish.TakeStand` |
| A rocket or shell that strikes or just misses | Smoke towards it and away at once, whatever came of the round and wherever the crew was going. The tubes fire `Laws.SimpleReaction` and the .4 s of a hand's movement after the flash or the hit. While a missile is on its way the thumb is on the button and only the movement counts. Rifle hits count the same on a hull without armour. A near miss is one that passes within `Laws.PassRadius` | `CrewReaction.Struck`, `Person.Deadly`, `Skirmish.ScreenThreat` |
| A duel | A closed crew with the shooter in its sights and a weapon that goes through him fires first, and lays no smoke in its own view, until something has gone through its hull since he began | `Skirmish.Duels` |
| Driven off again | Turned away twice within `Town.SearchRadius` on one order, however long the quiet between, it is done with hiding there. A crew that can take more drives on to where it was sent, the others go back to where they set out if no part of the way is covered, and either keeps to it while it is fired at. From one place to shoot from it goes only to another that is nearer to its goal, so never to and fro between two | `Skirmish.BreakOut`, `TakeStand` |
| When it has had enough | One more hit like the last would finish it: half its durability gone, one of the crew left, nobody but the driver for its only gun, or nothing aboard that fires again within `Person.QuietTicks`: the big gun empty or in a [long load](#tank-loading) and no other gun with a round for whoever is there. It breaks off and goes on only by a way no part of which is covered. That holds for the way back as well, and for the rest of its road once it has waited behind cover beside it. With a gun and a gunner it still looks for places to shoot from. The last man of a crew brings the wounded back to where they set out, by a way nobody covers. Without one he waits until his cover has been quiet for twice `Person.QuietTicks` (20 s) and then goes behind his own smoke | `Skirmish.GoBack`, `Skirmish.Spent`, `Shorthanded`, `Dry`, `Section.StepOff` |
| Where to, with nothing right behind it | The place within the 75 m of a town search it reaches soonest, its own road included. A turn counts as the road it could have driven in that time: on wheels the arc on full lock at the 2.6 m/s² of a corner, on tracks 4.3 m a radian. Backing up counts the braking (3.4 m/s²) and its reverse gear. The whole hull has to be out of the shooter's sight there and nobody reported may cover it. Shot at behind its cover by somebody who sees it there, it looks again at once and doesn't wait out the ten seconds | `Skirmish.WayOut`, `Person.TurnRoad`, `Person.BackRoad`, `Town.SearchRadius` |
| When it has arrived | Behind cover, with no round coming in and nobody it knows of who sees it there, it stays. A halt on the way counts as arrived only when it has left the place it was seen on by its own half length and doesn't block a door | `Skirmish.React`, `CrewReaction.Left` |
| Which places are covered | Those that somebody reported, or the launcher this crew last saw itself, sees from his window, at the height of its storey (`Look.PortLevel`), or from his spot and has a weapon that hurts this hull. The launcher counts as long as it threatens, and the man beside it doesn't take its place. For a man at an open gun, and for a crew that has had enough, a rifle counts too when it looks for a place to hide. Reports older than `Sighting` keeps them don't count | `Skirmish.Watched`, `Covers` |
| Crossing a covered stretch | As long as it is no longer than the hull drives in the 4 s of one opening burst, the turn at its start included. Shot at where it stands, it takes no way that begins by going to and fro, because backing up and pulling forward again lasts longer than that (5 to 10 s measured): the place lies inside its turning circle, or its hull would strike something in the first bend. Around reported weapons it changes its road for such a one only where the road it has costs more than the manoeuvre, counted as 28 m of open road as in the search for a turn | `Person.Leave`, `Person.RollsOnto`, `TurnSearch.ToAndFro`, `Laws.OpeningSeconds` |
| A launcher it can see | A closed gun fires if it is ready before the next rocket can come. Otherwise, and always with an open gun, smoke and out of its sight at once, also on its way. An open gun doesn't wait until it is aimed at: seeing people with a launcher is enough. Armour that none of its guns can hurt counts the same. If its own road leads out of the launcher's sight sooner than any other place it drives on | `GunReadyIn`, `ReloadTicks`, `Skirmish.MindDanger`, `Person.RoadToCover` |
| When it carries on | After the ten quiet seconds that also bring the crew back up, and only once nobody covers its goal and the way to it. Until then it fights from where it stands if it has a mark there, moves to a place where it has one, or gets nearer under cover, and the order shows "the way is covered by the enemy". When none of that is left, a crew that can take another hit goes on all the same. The order is paused and resumed, never replaced | `Person.QuietTicks`, `Skirmish.GoBack`, `Section.PauseOrder` |
| Stopping for a guided missile | Every crew stops, fires, steers it in and drives on. On a run, a withdrawal, boarding or unloading it neither stops nor fires. It doesn't stop twice for a target it never got a shot at. Getting out of the way comes before a missile on its way, and the order stands | `Skirmish.StopsForMissile` |
| Infantry before armour | If more than half the squad stands in the open in the view of an armoured gun and nobody has anything that reaches it and goes through, all of them run, pinned or not, by the pace law, until it can't see them. A rifle at an open hatch is an answer to a gun truck, a hand grenade to anything but a tank. Whoever is sent to take that vehicle goes on. They choose the nearest house with room for all, or the nearest place behind something, by metres to run: round a corner a gun that drives sees them again, so a corner costs the way there and from there to the house, and its own way once more for each flank that is seen and if the gun looks into it by the time they are there. For a moving tank, project its reported position along its heading by speed × (age of sighting + run time). The squad uses its distance to cover and each man uses his own distance to a spot, both at the leader's fit relief pace. At half a `FightingInterval` spacing each man prefers a spot hidden both now and when he arrives. If none lasts, he takes the nearest one hidden now. Every `ScanInterval` they look whether it sees one of them, and run on if it does. "Running for cover" is said on the way (`OrderPause.Breaking`), "out of sight" (`Outgunned`) only when it sees nobody. In the house they keep below the sill at every window it can look into and keep watch at the others. Open gun pits and outposts hide nobody. Whoever has smoke throws it between them and the gun. They go back when nobody has seen or heard armour drive within `Town.SearchRadius` for `Person.QuietTicks` and none sees their goal, the place it drove them from or the place they leave | `Skirmish.HideFromArmour`, `OutOfItsSight`, `GunOnArrival`, `BehindOneWall`, `Beaten`, `Lurks`, `LooksIn`, `Person.Fleeing`, `Sighting.CanAnswer`; `ShelterChecks.TankDrivesUp` |
| A man whose way leads past armour | He goes round it, 9 m clear of it, and never cuts that corner back across its front. With no way round he waits until it has gone. If he has seen it within the last second and where he is going is hidden from it and nearer than it is, he runs on: in front of its gun nothing is worse than to stand still | `Person.WaitTurn`, `Person.BlockedByArmor` |
| A squad shot at by somebody none of them sees | Whoever a round was meant for hears its side, however wide it goes, and so does everybody it passes within `Laws.PassRadius`. From then on they fire at the likeliest place on that side, by the same choice as a crew: where one of them saw somebody, the house with the most men reported in it, the one with the most windows looking at them, or the walls and hedges 20° to either side. Never at the true place of a man they don't see. Rounds from an aircraft start none of this, for a crew neither: it is loud and in the sky, and nobody takes it for a man at a window. The cone is ±45° for them as well: the crack of a bullet comes from beside its path and not from the muzzle, arccos(1/M) off it, 60° at Mach 2. They keep to one place as long as somebody with a hand free gets a round there, and to nobody's place while one of them sees somebody elsewhere or lost him within `Person.ContactMemory`. It ends when nothing has come from that side for `Person.QuietTicks` or one of them saw somebody go down over there, and they keep a third of their ammunition. After that every second one of those on their feet keeps his eyes on the last place they fired at, or on somebody reported nearer than that, while the others look round, until nobody has it in his sight and reach or their own side holds the house. A second side counts once the first has been quiet for `Person.PressureMemory`. Whoever sees somebody fires at him instead. On the way the half that covers the other fires. Two men are enough for that. Where only one half is left on its feet, every second of those still walking stops for one burst per attack, a man alone as well. On the way to a house it is the same, except for the last bound to its door, one rush long, and before a house held against them: those they run. A march that happens to lead away from the enemy is no retreat, only an order to fall back is. The burst ends that halt, not a time. On the run nobody does. Whoever covers stays down until it is his turn, and whoever stopped for a burst until it is out. A pinned man doesn't. Hold Fire and a target they were given come first. A place they were given to fire at stays their mark when they are shot at on the way. A man in a house counts only where his own window looks onto the place. A hidden squad stays silent until somebody aims at it | `SquadAnswer`, `Skirmish.AnswerFire`, `LikelyPlace`, `Person.AnswersFire`, `Person.EverySecond` |
| Arriving in a town | With nobody reported and no front drawn, a squad takes the cover around the point (`Battlefield.CoverPlaces`) that faces the nearest street of the town its own side isn't known to hold, inside the street it was sent to | `Skirmish.OpenStreet`, `Skirmish.PlanMarch` |
| No shot from here | Once per order a unit goes to the nearest ground from which it sees and reaches the known enemy, within its street, or in the open at most half the distance to him (`Skirmish.WatchReach`). On foot only into cover if he could hit them there | `Skirmish.HaveShot`, `Skirmish.FiringPosition` |
| Out of rounds before a held house | Hidden means that no window of the house sees the place and no grenade out of it falls there (`Person.LongThrow`). They wait at the last such place on their way. They walk to stores only if no gap in view of the house takes a run longer than somebody needs to find them: `Laws.SearchTime` × `Person.Pace`, about 14 m | `Structure.LastCover`, `Skirmish.AwaitRounds` |
| Under a scout drone | A squad that hears one (`Skirmish.DroneDb`) or has somebody watching it looks up. Whoever is free goes once per flight and order: the gunner stays on it, the one nearest to it calls it out and goes one `Person.ContactInterval` later, the others after their own reaction time. The place is the nearest by the rule for cover under fire, hidden from the drone where it is now. As it circles, each place also costs the way he could run in one loop (2π / `DroneOrbitRate`), times the share of eight sides from which a drone 45° up sees him crouch there. On the march, on Hold, in a house or a trench nothing changes, and nobody walks back. Eight sides and 45° are the grid of the estimate, not a measured flight | `Skirmish.HideFromDrone`, `Person.HideFrom`, `Battlefield.OpenSky` |
| A rifle on a scout drone | The aim stays up from shot to shot while he watches it. When he brings it down he follows the free fall until it lies, for `Laws.SimpleReaction` more, then lowers the weapon once | `Skirmish.FollowsDown` |
| How long one rush lasts | 74 to 88 ticks, 3.7 to 4.4 s, for one half of a squad under cover of the other and for a man on his own between two halts to fire. Also the last bound to the door of a house, which nobody interrupts to fire back. [FM 21-75, chapter 3](https://discmaster.textfiles.com/file/12458/Ebooks.tar/Text%20-%20Millitary%20-%20US%20ARMY%20-%20FM%2021-75%20-%20Combat%20Skills%20Of%20The%20Soldier%20%5B08-03-84%5D%20%28PDF%29.zip/US%20ARMY%20FM%2021-75%20Combat%20Skill%20Of%20The%20Soldier/ch3.pdf) gives 3 to 5 s, too short for an enemy to follow him with aimed fire | `Person.RushTicks`, `Person.HouseBound` |
| Infantry shot at from two sides | One man with nothing to shoot at turns to the second side. A quarter of a circle ahead of somebody counts as watched | `Section.WatchBehind` |

Hold keeps a vehicle in its place. It still turns, fires and uses smoke.

### A man at a window or a lip

`Combat.cs`, `Structures.cs` and `TrenchLinks.cs`, the same for a player and the computer. No clock lifts or lowers anybody. No new range, time or strength:

| What | Rule | Where it comes from |
| --- | --- | --- |
| Down | A near miss that would make a man lying flat start (`Laws.Startle`) puts him below the sill if it presses him, or if it is the first of a burst and he aims at nobody. A pin does too. It takes the 8 ticks of getting down (`RiseTicks`), 8 more if he was surprised, and as long again as he is pressed: (strain − `Laws.Pressure`) × 7 s. Once down he stays down for 3 s after each round within a metre (Storr's rate for keeping a man down, `Laws.RefreshSeconds`). Rounds that don't press him hold him neither down nor from his shot. While his next round isn't due he goes down if there is time to get down and up again | `Person.Suppress`, `Laws.PressedSeconds`, `Person.PutDown` |
| Up | As long as he is shot at, aims or heard of somebody within the last ten quiet seconds that also end an alarm. Down for a near miss he keeps his place at the lip of a trench. He changes his magazine there too, with head and rifle below the lip, and steps back only after his watch | `Person.Cover`, `Person.QuietTicks`, `Person.ParapetFooting`, `Person.EyeHeight` |
| On a flat roof | He fires from one knee: his rifle at 1.02 m clears the parapet of .86 m and his chest is behind it. Behind one of 1.05 m, as in Fallujah, he bends as low as lets the rifle clear it by the same .09 m as at a trench lip. He stands only when the straight line from there to his man meets the parapet, on level ground nearer than about 15 m or far off to the side, and kneels again when it no longer does. He takes those he can reach from the knee first, unless one is within 25 m. Told of one that near whom the wall hides, he is up before he sees him: rising takes 0.7 s. What shows of him over the parapet is the area a round can hit | `Structure.RoofStance`, `Structure.PortHeight`, `Skirmish.TorsoHeight`, `Structure.RoofRim`, `Person.BoreOverLip`, `ShotPath.VisibleArea` |
| Rifle up | At his man, at the place he last knew of or where the rounds come from, for as long as he is up. It stays there between aimed shots and while he kneels or rises. A magazine, a grenade, a dive and going down flat take his hands | `Person.Points`, `Person.Expects`, `Person.HandsReady` |
| Looking round | His eyes go from the middle of the window to one side, back and to the other, 3 to 5 s on each. **By eye:** those seconds and the 23 to 42° to a side The body turns only when what he watches is farther round than his arms carry the rifle (18°), and then all the way | `Person.LookRound`, `Person.AimedShare` |
| A house just taken | Whoever searched it reports the men found there, so that nobody outside goes round its windows any more | `Structure.Surrendered`, `Skirmish.ReportLoss` |

### Turrets and where a crew looks

`Turret.cs`, the same for a player and the computer. The rates are the ones in [the roster](ROSTER.md). New is the time τ a drive needs to reach them:

| Drive | τ | Source |
| --- | --- | --- |
| Gun turrets up to 30 mm, roof guns, pintles | 0.5 s | [MIL-T-63533](https://mil-spec.tpub.com/MIL-T/MIL-T-63533/MIL-T-6353300006.htm), 3.4.1.5: at least 60°/s and 120°/s². [Sea Snake 30](https://www.rheinmetall.com/Rheinmetall%20Group/brochure-download/naval/B432e1225-Sea-Snake-30-naval-RCWS.pdf): 60°/s, 120°/s². Other stations lie on both sides, 0.3 s (Trackfire ARES) and 1 s (MSSA). A gun swung by hand gets the same, no figure was found |
| Tank turrets | 1.07 s | [MIL-T-62222](https://mil-spec.tpub.com/MIL-T/MIL-T-62222/MIL-T-6222200044.htm), 4.6.17.3.4.1.2: about 400 mils from a stop to full speed. At 750 mils/s, the rate usually given for an M1, that is 2 × 400 ÷ 750. The 750 was not found in an official source |

What the crew looks at, the first that applies: its target or the place it fires at, the enemy it was ordered to attack, where fire comes from. After that the gun stays there for 5 s. Then the side street at a corner, on the road straight ahead, and standing still a sector: the nearest enemy the side still trusts its report of, else ahead. Vehicles within 45 m of each other share the sides. A sector lasts 5 to 10 s with an enemy reported and 12 to 30 s without. These times, distances and angles are **by eye**.

Under way the gun covers the road 40 m ahead and stays where it is while that lies within 15° of it, so the hull turns under the turret in a bend (`RoadSector` and `SectorHalf` in `Turret.cs`, both **by eye**, owner movement).

While the gunner's seat is empty the turret goes at half speed (**by eye**) and doesn't look around. Once somebody has taken his place it has its full speed again. A gun that points ahead is locked to the hull and turns with it. Everywhere else it is steady over the ground, and it follows a moving mark at the mark's own rate. Without the lock it chased every correction of the driver.

32 ordinary battles of 14 minutes between two computers, half on Red Salt and half on Foundry, before (a79ec2e0c) and after:

| Main turrets | Before | After |
| --- | --- | --- |
| Share of the time still | 17 % | 71 % |
| Changes of direction a minute | 24.7 | 6.4 |
| The same with nobody in sight | 12 %, 21.5 | 84 %, 2.2 |
| Greatest change of speed in one tick | 137°/s | 9°/s |
| Sight to first shot, median and mean | 1.50 s, 2.29 s | 1.70 s, 2.45 s |
| Standing with an enemy reported within 150 m: gun within 30° of him | 23 % | 68 % |

The battles are not paired. A second set, after joining the next version, gives 68 %, 7.3 a minute, 12°/s, 1.75 s and 61 %. With a target the gun still changes direction 18 times a minute, 28 before: it reaches one man, follows him and goes on to the next.

### Getting out of a lost vehicle

A vehicle with a third of its hull left or less burns, and nobody aboard can put that out. Whoever can still drive takes
it to the nearest base or supply truck that repairs, by a road that no reported weapon covers for longer than the 4 s it
takes to find and aim (`Laws.OpeningSeconds`), and goes on with the order once it is mended. Without such a road the crew
pulls up at the first place out of sight and gets out. A gun that has fired within those 4 s keeps its crew aboard, and so
does an order given to the burning vehicle until it has been carried out. A crew that can't drive and has no answer to
whoever fires at it leaves too. Two radio calls: when the hull catches fire and when they act on it (`Skirmish.MindFire`).

Everybody in the crew who isn't wounded gets out, one after the other. The first reaches the
ground 3 s after the loss and the next every 2.4 s, or every second where a cannon or launcher
set the hull alight. **By eye**, to fit the climb in the picture and the growing fire. They get
out beside the hull, 0.55 m clear of it, on the side away from the fire and where nobody reported sees them, if there is
such a place. From there each runs to the nearest ground out of everybody's sight and at least 12 m (`Look.Close`) from the
hull, and sets out for home when nobody who was seen within the last 10 s looks at the ground round it. Nobody gets out where the ammunition goes up.
`VehicleCrew.BailOut` owns it for every army. At home each counts as one of the staff again.

A wounded man behind a cab door is pulled out by the first of the crew who lands in front of it (`LastOut.cs`), where a hull
has such doors (`Plates.CabDoor`). Both doors are used only while neither side is seen by the enemy. He sits as hurt as the hit
left him: no wound is added, and bleeding, treatment and the drag to cover are the laws every other wounded man has.

| Step | Number, all **by eye** to fit the recorded movement `unload` |
|---|---|
| The mate steps round to the cab | 1.5 s (`RoundTicks`) |
| Leans in and gets hold | 1 s (`Grasp`) |
| Goes straight back until the boots are off the sill | 1.45 m in 1.5 s, the first half second to get him moving (`PullWay`, `Backwards`, `Setoff`), so 1.16 m/s |
| Stands before the door | within 0.3 m of its middle (`DoorHalf`), the wounded man 1 m inside (`SeatReach`) |
| Picture only: shoulders in the seat, share of the pull until the fists carry him | 1.3 m above the ground, 0.13 (`RescuePose.OverSill`) |
| Picture only: let down over the edge | at most 1.5 m/s |

From there he is dragged to the nearest place out of sight, or five metres straight away from the hull where there is none.
When the mate is hit or has to leave him first, the man falls out at the door, and whoever got out comes back to him.
An order comes before all of it: the mate lets go in the tick it arrives, before, during and after the pull, carries it out
and only then comes back. He doesn't begin where the hull burns (`Person.OnFire`), and while he still steps round he runs when
rounds come in (`Skirmish.CanFetch`). A gun that only has a view of the door is no reason to leave the man inside. For the way
back to him the rule for every wounded man holds (`AidRisk`): not to a place a known gun covers. He calls it in once, with the
lines for one man wounded that every army already has (`RadioNet.Fetched`).
A hull whose only way out is a roof hatch keeps its wounded inside: there is no recorded movement of a limp man being lifted
through a hatch.

### Exposed crew and riders

`OpenSeat.Visible` supplies the height above the local hatch, shield, cab or bed from the
shooter’s direction, including crew movement. Integrate the widths already used by
`ShotPath` from the crown down. The head is 0.28 m wide over 0.29 m of height, the shoulders
0.62 m over the next 0.35 m, the trunk 0.44 m over 0.29 m and the legs 0.38 m below that.
Add the areas of the occupied seats. An unarmoured cab retains one chest area for its
protected occupants. A closed armoured hull offers no small-arms target.

The same normal pattern gives the hit chance for the total visible area. Given a hit, the
fraction for each person is their area divided by the total. Reuse the hit roll for this draw.
The model treats the patches as a single target and neglects overlap between riders.
The ray still has to reach the selected person. A rider who moves out of it while a round
is in flight does not take the hit. Only an unobstructed trace to a still-visible seat
keeps the seat number at impact. In the paired pickup check the same ray hits the rider
when he stays up and the cab behind him when he ducks.

Settled rifle against one armoured hatch, with the six-point fit on both sides. The old
rule took the chance for a chest times 0.24 times visible height divided by 0.84 m.
Percentages precede obstructions.

| Visible height | Area in m² | 100 m, old → new | 200 m | 300 m | 600 m |
| --- | ---: | ---: | ---: | ---: | ---: |
| Closed | 0 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 |
| 0.08 m | 0.0224 | 0.62 → 2.34 | 0.17 → 0.59 | 0.08 → 0.26 | 0.02 → 0.07 |
| 0.29 m | 0.0812 | 2.24 → 8.21 | 0.63 → 2.12 | 0.28 → 0.95 | 0.07 → 0.24 |
| 0.84 m | 0.3862 | 6.48 → 33.47 | 1.82 → 9.69 | 0.82 → 4.43 | 0.21 → 1.13 |

### Close shots inside a trench

The original positional floor of 28 cm gave a visible head only 15% hit probability even at
arm’s length. A trial limiting it by bearing alone stopped all 1,024 targets in the opening
burst check at five game metres. Using the visible disk for initial aim instead gave 965
touched and 668 stopped, with all original marks intact. The rifle pose check gave 878 hits
at half a metre and 838 at five metres out of 1,024 each. Every listed distance is in game metres.

On the trench and pressure build (`70226ad2c`) with and without direct fire, play both seats
at each of 12 starts. Before the first throw, the supporting guns at 129 m gave the same 0.123
passes within 1 m and 0.519 distance-weighted passes per mobile defender-second. Both builds
averaged 1.17 throws. In the trench, attackers firing from at most 3 m hit 260/320 → 237/511.
Mobile defenders left rose from 0.13 to 0.92 (+0.79 ± 0.23 across seed pairs).

### Who blocks a rifle shot

For two people on foot outdoors, the scan allows for a step and dispersion up to the
aim point. A friend centred beyond that plane can still have a limb in the bore.
Use the actual pose there. The same squad knows its outdoor positions. Other friends
need line of sight. Before spending a round, `Shoot` checks the first contact on the
sampled path, including any travel beyond the aim point. Hold if that contact is
one of our own, seen or not. A wall or the ground can take the round first. The scan
never draws an error or searches along the whole possible flight.

The check before the round is spent covers every rifle and machine gun a person fires,
also from a window, at one, and across a doorway, where the scan ends at the target.
Until 25 December it covered open ground only. In 576 attacks on held houses (starts 1–192,
one squad from 12° and from 70° beside the covering fire, and a second covering squad)
15 of the attackers were then hit from the other side of the door, past an enemy standing
in it. With the check nobody was, 235 houses were taken instead of 236, and 565 of the
576 fights ended the same. In 80 town battles of 20 minutes (both maps, starts 9001–9040)
rifles and machine guns hit nine of their own before and none after.

The gunner saw all nine. Their squads' last position reports, which he also has, were 2.8 m
off on average, too coarse to shoot past somebody by. They do tell him that comrades are
out there. So smoke is no reason to fire: a squad without the order to cover, 95 m straight
behind the runners, used to hit two of them in their smoke in 144 attacks.

At contact, use the existing muzzle reach plus half the spacing between two bodies
(0.68 + 0.69/2 = 1.025 game metres). This is a game geometry assumption. A miss
keeps its lateral offset. `ContactMiss` projects the signed vertical offset below
the floor for a short round or forward along it for a long one. The trace finds
the actual surface. No range compression applies to bodies, rooms or the barrel.

On `068ee7a31` both `SuppressChecks.Trench` assaults hit a friend. Both now finish
without doing so. Two pairs approaching one defender from opposite ends of a trench
held fire until their leaders were within 0.95 m. In 12 starts per seat they fired
0 → 72 rounds and cleared 0 → 24 positions within 250 ticks, with no friendly hits.
`BuildingChecks.SteepAngles` traces both ways along the post office corridor and
stairs. Walkers cannot fire indoors, so this checks the surfaces only.

### Fire through windows

In `SuppressChecks.Standing` the guards used to fire while taking their posts. Over 120 placements
they hit their selected attackers 318 → 339 times and somebody else 102 → 226 times. The waiting
squad lost 0.43 ± 0.09 more mobile men before the order and fired 27 ± 4 fewer rounds. Time down
at the windows fell from 67.1% to 62.1% (−5.0 ± 1.1 points). With both sides holding fire during
setup the squad fired 264 rounds on each build. Time down changed from 82.00% to 82.25%
(+0.26 ± 0.13 points). Neither the rate of fire nor the spread was adjusted for the check.

Replay each shot segment past the occupied front windows 48 m from the squad. Apply the shared
screened pass, recovery and pin rules at port height, or at ducked height while predicted pinned.
A pass that presses him also counts as down until the pressure has eased, and one within a metre then
keeps him down for 3 s, as in the game. The start of a burst puts down only a man who aims at nobody. That is left out.
On 28 December 2026 the 12 placements gave 61.0% predicted and 65.7% observed. While fire came as Storr
describes it (four passes within a metre in 4 s, then one every 3 s) the men were down 83% of the time,
73% before `calm-windows` and 66% with it. The table is from before these rules.
Compare seconds pinned or ducked after the first five seconds of 30. Allow three standard errors
of the paired differences across placements. The old 65% came from a previous game result.

| Placements | Predicted down | Observed down | Observed minus predicted, points | Lower mark |
| --- | ---: | ---: | ---: | ---: |
| 12 in the check | 81.50% | 80.76% | −0.75 ± 0.66 | 79.52% |
| 48 | 81.33% | 81.45% | +0.13 ± 0.31 | 80.40% |
| 120 | 81.80% | 82.25% | +0.46 ± 0.16 | 81.31% |

## Kinetic rounds and armour

Use the contacted part's own facing and normal. A moving vehicle can put a different plate across the
ray. Recheck the pending damage on that contact. An estimate from a report only has hull aspect and
range. In both cases `Shot.HullDamage` asks `Laws.ThroughPlate`.

The [U.S. Army TRADOC Worldwide Equipment Guide, September 2001](https://man.fas.org/dod-101/sys/land/row/weg2001.pdf)
gives the following historical examples. Their use across present-day weapon families is a **game proxy**.
The table does not establish current ammunition performance, composite armour ratings or crew losses.

| Source table | Input in mm of rolled homogeneous armour | Use |
| --- | --- | --- |
| BTR-80A, 30 mm M929 | 55 at 1 km, 45 at 2 km | Autocannon reference and range loss |
| T-62M, p. 4-13, 115 mm BM-6 | 237 at 1 km | Older tank round |
| T-64B, pp. 4-14.1–4-14.2, 125 mm BM-42M | 590–630 at 2 km | Midpoint 610 for the larger tank guns |
| T-64B, p. 4-14.1, turret front | 450 against kinetic rounds | Common heavy front reference |

For bore d in mm and range k in km use `P(k) = P₀ exp(log(55/45) × (30/d) × (k₀−k))`.
For 23 and 25 mm the 1 km value scales with d/30. This is an extrapolation from one pair of ranges.
[NASA Glenn, Drag Equation, first equation](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/drag-equation/)
gives quadratic drag. For fixed shape, density and drag coefficient the area-to-mass ratio scales
as 1/d and speed decays exponentially with distance. We assume the same form for penetration.

[Don Loughlin, ARMOR, May–June 1997, p. 13, table 2](https://www.benning.army.mil/armor/eARMOR/content/issues/1997/MAY_JUN/ArmorMayJune1997web.pdf#page=15)
estimates a T-62 upper bow of 102 mm at 60° (204 mm along a level ray) and turret front of 242 mm.
Tank sides use the 79 mm upper hull and 153 mm turret values, neglecting the turret's 5° tilt.
The rear uses half the upper side. Light plate equivalents of 45 mm on an IFV bow, 25 mm on other
light bows and sides, and 15 mm behind are game assumptions. The plate's own slope is already
in the front reference. Apply only the additional aspect with
[Randjbaran et al., 2017, §2.2](https://www.researchgate.net/publication/312067528_Effects_of_Sloped_Armour_in_Ballistic_Impact_Resistance_-A_Review_Paper).

Compare P times the absolute ray-normal cosine with plate thickness T. A stop contributes zero.
Assuming constant work per mm, the residual speed fraction is `√(1 − T/(P × cosine))`
(compare the energy balance in [Çakır, 2017, §3.1.4 and fig. 55](https://etd.lib.metu.edu.tr/upload/12621401/index.pdf#page=68)).
The conversion to game damage uses that fraction times d/120 times two thirds of hull strength,
rounded with a minimum of one for perforation. The scale keeps a full-bore through hit near
the old 13 of 20. The existing crew, casualty and wreck rules consume that damage at impact.
Launchers, the 73 mm gun, blast, unarmoured targets and staged shots with no bore retain game
settings. No blast radius, fragment, building or personnel effect changed here.

A Hellfire that hits a hull finishes it, whichever aircraft launched it. This is a game rule, held once in
`Shot.HullDamage` and asked by the gunship, the Reaper, the preview and the reservations.

| Normal impact, hull points | Previous | 400 m | 1,000 m | 2,000 m | 3,000 m |
| --- | ---: | ---: | ---: | ---: | ---: |
| 25 mm against IFV front | 1 | 1 | 1 | 0 | — |
| 30 mm against IFV front | 1 | 1 | 1 | 0 | — |
| 30 mm against tank rear | 1 | 2 | 2 | 1 | — |
| 115 mm against heavy front | 4 | 0 | 0 | 0 | 0 |
| 115 mm against steel front | 8 | 5 | 5 | 4 | 3 |
| 115 mm against tank side | 10 | 11 | 10 | 10 | 10 |
| 120 mm against heavy front | 8 | 8 | 7 | 7 | 6 |
| 125 mm against heavy front | 8 | 8 | 8 | 7 | 7 |

### Grazing a plate

At impact, use the final plate and the damage calculation above. A dart or autocannon round
can glance away only if that plate stopped it. For unit incoming direction `i` and outward
normal `n`, take the smooth, elastic limit for direction alone. Keep the tangent and reverse
the normal component, giving `r = i − 2(i·n)n`. See [Rensselaer Polytechnic Institute, Advanced
Computer Graphics, spring 2023, lecture 8, p. 19](https://www.cs.rpi.edu/~cutler/classes/advancedgraphics/S23/lectures/08_rigid_body_deformation.pdf#page=19)
and [Pharr, Jakob and Humphreys, 2023, §9.3, Reflect](https://www.pbr-book.org/4ed/Reflection_Models/Specular_Reflection_and_Transmission).

The game keeps only a forward skip. For angle α up from the plate, `−i·n = sin α` and
`i·r = 1 − 2 sin² α`. Both must be positive, so the angle must be below 45° and the plate
must also satisfy `P sin α ≤ T`. The 45° boundary follows from forward travel. This geometric
game convention leaves real material failure and deformation unmodelled. The forward fraction `i·r`
replaces the random grazing factor in the existing spent-round reach. The 24 m and 16 m
maximum lengths remain game scales for cannon and autocannon. The first obstruction ends
the leg. The original shot carries the spark and visible path at impact, with no second launch.

`BehaviorChecks.KineticRicochets` sends all six bores against a tank and checks a penetrating
dart separately. On c1b56c5d1, 24 paired 12-minute starts per map (9001–9024) matched all
48 final state hashes. The staged contacts establish that the new path actually fired.

### Stopping a vehicle and getting it moving

A surviving hit with positive hull damage breaks the first track plate it crossed.
The two model boxes in `VehiclePlates` set the area exposed on each face.
A turret hit tests the gunner's seat. A cab stop leaves the gun crew in place.
The first paid point restores the track. A separate crew wound still needs treatment.

`Laws.RepairSeconds` takes 47.5 minutes from four people for a track, 3.2 man-hours on the work clock.
The [Sullivan Cup crew](https://www.dvidshub.net/news/88464/heavy-metal-regulars-claim-sullivans-cup-take-first-place-among-14-other-teams)
reported a planned 45–50 minutes and a winning 29 minutes. The [event account, p. 46](https://media-cdn.dvidshub.net/pubs/pdf_10563.pdf#page=46)
describes replacing eight blocks. The midpoint is a game proxy for field repair on all tracked vehicles.
A point of hull takes one man-hour, 7.5 s for one pair of hands. [FM 101-10-1/2, 1987](https://archive.org/details/FM_101_10_1_2_O_T_L_D_D_P_F_1987),
table 2-25, note: "the average repair time for the reparable losses is 10 manhours". It speaks of main battle tanks.
**Game choices:** the average loss is half a tank's hull, ten of its twenty points, and a point is the same damage on
every vehicle. Everybody in the crew who is still fit works, and up to two engineers beside the hull. An engineer does
one and a half men's work, a Russian one a third more than that. A tank crew of four mends a point in 1.9 s, a truck's
two in 3.8. It was four seconds for all, three with Russian engineers. `SupplyChecks.RepairTime` times it with half of each hull gone.

### Relief at an exposed gun

The [Connecticut Guard's downed-gunner drill](https://www.army.mil/article/269356/connecticut_army_guard_mps_conduct_vehicle_gunnery_training)
has the truck commander take the gun. It gives no standard time. The game's delay is **derived**.
`VehicleCrew.Relieve` uses one passage through the vehicle (`Profile.PassageTicks`) as a proxy for
changing places inside. The man then has to come up to the grips (`OpenSeat.Travel`).
Main guns include `VehicleGun.SettleTicks` in the change. Tank hunters and secondary mounts
already time their own aim, which can overlap rising. Cover and reloading can delay the next shot.

A hit or passing round keeps the relief under cover through the existing ten seconds of
crew shelter. A change in progress pauses for the same interval. The last driver keeps the
wheel under fire. On that report the commander can order a return for treatment even
when the hull is sound, subject to the usual checks on the road and the need to defend.

The first fit crew member after the driver and main gunner leaves his own station empty.
Only a stationary vehicle without a spare can put the driver on its main gun. A move order
takes effect on receipt. The vehicle waits one more `Profile.PassageTicks` for him to get
back behind the wheel. Neither seat is occupied on the way. A rider stays with his squad.
Each wound still costs the usual loading time and treatment. A hit at the gun goes to
whoever occupies it now.
`CrewChecks.GunRelief` checks a second hit, treatment and a driver moving off over 24 seeds.

## Wounds and first aid

[Combat.ResolveInjury](../Assets/Scripts/Simulation/Combat.cs) still owns the hit. Fire determines where a
round lands. The existing severity, injury count and fate decide immediate death, loss of mobility or a
walking wound. Only a living, incapacitated person bleeds. The visual impact cue never decides the outcome.
Passengers use the person rule. A disabled crew seat still belongs to hull repair.

### Loss without help

| In [Laws.Wounds](../Assets/Scripts/Simulation/Laws.Wounds.cs) | Source and units | What the game assumes and checks |
| --- | --- | --- |
| `WoundSite` | [Culhane et al. 2025, table 1](https://pmc.ncbi.nlm.nih.gov/articles/PMC12459946/), total patients. Distal upper 144,687, distal lower 99,872, junctional lower 9,049, junctional upper 10,656 and neck 39,275 | Use these five counts as relative weights among sites the drills cover. The last three share packing. This civilian registry can count one patient at several sites. It gives a proxy for the mix of cases, never a second hit roll. Hash the existing scan turn and injury count once per wound identity. `VeteransChecks.WoundLaw` checks the shares over 65,536 possible starts. |
| `Flow` | [Vega et al. 2022, fig. 3C–D](https://pmc.ncbi.nlm.nih.gov/articles/PMC8839681/), synthetic arm and leg, high setting read to the nearest 5 mL/min, 245 and 265. [Sussman et al. 2026, p. 639, fig. 3](https://pmc.ncbi.nlm.nih.gov/articles/PMC13246187/), 500 mL/min, which its introduction gives as the normal flow through the common neck artery, not a setting of its trainer | Constant flows: two trainer settings for the limbs, the whole flow of the artery for all junctional wounds. No claim that people lose blood at a fixed rate. |
| `BloodLoss`, `LossTicks` | [Gutierrez et al. 2004, pp. 373–374 and table 1](https://pmc.ncbi.nlm.nih.gov/articles/PMC1065003/), 70 mL/kg and a 70 kg reference adult. Class IV above 40% loss lists lethargy. [Potente et al. 2020, pp. 1123–1124 and table 1](https://pmc.ncbi.nlm.nih.gov/articles/PMC7181451/) describe and question a historical 50% lethal threshold. | The game uses the 40% boundary for loss of response and 50% for death. Neither is a clinical prediction. `WoundLaw` checks the first crossing of both volumes at 60, 70 and 90 kg. People have no individual weight stat, so play uses the reference adult. |
| `Shed`, `PoolReach` | [Rawls, Brakensiek and Miller 1983, table 2](https://dnrftp.state.co.us/DWR/DamSafety/HydrologyGuidelines_doNOTdelete/Guidelines_References/Rawls%20et%20al%20Green-Ampt%20Infiltration%20parameters%20from%20soils%20data%20ASCE%201983.pdf), sand: takes 11.78 cm of water an hour, dry pores pull with 4.95 cm, 0.417 of it is room. Blood is four times as thick as water (textbook value, not looked up). | **Picture only.** Green and Ampt: Q = K × (A + 4.95 cm × 0.417 × A² / V) for flow Q, area A and volume V so far. So a pool on sand grows to a radius of 18 cm at 500 mL and 25 cm at 2.45 L for an arm. On a road or a bridge it lies 3 mm deep, 23 and 51 cm. It grows with the wound's own `Flow` on `WoundClock` and stops under a helper's hands. |

**By eye** in the picture (`FieldInjuries.cs`): a man killed outright loses 500 mL. A wound that shows no place of its own is an arm, the commonest. Blood
reflects 0.075, 0.031 and 0.020 of red, green and blue, a tenth of the sand's own light, brown as it turns within the hour. The smear behind a dragged man
and the drops of a walking one have no law. Until 26 December a pool was up to 1.1 m long and painted 0.31, 0.008, 0.012 at every hour, in shade and at night too.

`BloodLoss` divides the volume shed by the starting volume for the reference adult.
`LossTicks` rounds each crossing up. Untreated survival is the share of patients in classes
whose deadline has yet to pass, weighted by the registry counts above. At real speed the
three deadlines span 4.9–10 minutes. For context, [Nijhawan et al. 2026, fig. 1 and accompanying results](https://academic.oup.com/bjs/article/113/10/znag030/8527067)
report a median of 12 minutes from injury to arrest among prehospital trauma deaths, with the middle half
at 6–24 minutes. Those cases include other injuries and emergency care. They cannot establish an untreated
survival curve for these wounds.

| Clock | Death in game seconds, arm / leg / junction | Arrive before, seconds, same order | Still reachable at 20 s / 30 s / 36 s / 40 s |
| --- | --- | --- | --- |
| 1 : 1 | 600 / 554.75 / 294 | 582 / 536.75 / 276 | 100 / 100 / 100 / 100% |
| 1 : 10 | 60 / 55.5 / 29.4 | 58.2 / 53.7 / 27.6 | 100 / 80.6 / 80.6 / 80.6% |
| **1 : 5** | **120 / 110.95 / 58.8** | **116.4 / 107.35 / 55.2** | **100 / 100 / 100 / 100%** |
| 1 : 15 | 40 / 37 / 19.6 | 38.8 / 35.8 / 18.4 | 80.6 / 80.6 / 47.7 / 0% |
| 1 : 120 | 5 / 4.65 / 2.45 | 4.85 / 4.5 / 2.3 | 0 / 0 / 0 / 0% |

These shares describe a squadmate able to start pressure immediately on arrival. Subtract the rounded
pressure time from the deadline. At work speed even a short walk often takes too long. At body speed a
squadmate could spend over six minutes packing one wound. **1 : 5 is a play choice** (28 December 2026, until then 1 : 15).
Player report: "the timers are way too low". A tourniquet takes as long as it looks, and one to two minutes to live leave time to
drag a man behind something before anybody treats him. Packing takes 74 s, or he is carried to a doctor. Walking, carrying and turning keep their own clocks.

### Treatment and recovery

Use `AidSeconds = application seconds / first-pass success fraction / WoundClock`. Repeated independent
attempts with the same duration would take this long on average. Use the measured central time even where
the paper gives a median. The game charges the work deterministically. It never turns a failed application
into another chance of dying. `PressureTicks` runs **within** the first stage.

| Procedure | Open measurement | Use and check |
| --- | --- | --- |
| Pressure and packing | [Blix et al. 2017, p. 848 and case 2 results](https://pmc.ncbi.nlm.nih.gov/articles/PMC5518435/). Median control 18 s for EMTs and 8 s for army medics. Army medics spent 5 min 47 s packing, 28 of 30 approved. | Use these groups as proxies for basic and prepared help. Pressure controls loss after 72 or 32 ticks respectively. Use the approved packing drill for both, 74.36 game seconds including pressure. |
| Limb tourniquet | [Wang et al. 2021, table 1](https://pmc.ncbi.nlm.nih.gov/articles/PMC8290695/), buddy application. Simulated conditions, arm 48.85 s at 92.30% effectiveness, leg 85.75 s at 84.62%. Ordinary conditions, arm 39.36 s at 93.85%, leg 74.32 s at 81.54%. | Use simulated conditions for a squadmate, base or field truck. Use ordinary conditions as a proxy for a prepared medic, clinic or ambulance. The study measured the effect of setting. Arm 10.59 / 8.39 s and leg 20.27 / 18.23 s. `WoundLaw` checks all three sites and both settings. |
| Walking wound | [Brauckmann et al. 2026, p. 1, abstract results](https://link.springer.com/article/10.1007/s00068-026-03247-9), mean simulated dressing application 51.20 s. [Kabeer et al. 2019, Methods and table 2](https://pmc.ncbi.nlm.nih.gov/articles/PMC6819061/), about two minutes of initial pressure. A second dressing was needed in 20/57 cotton and 8/47 chitosan cases. | Proxy for first-pass retention on a walking wound, 37/57 and 39/47, distinct from final haemostasis. That gives 15.77 and 12.34 s. A helper's single field dressing saves `1 − (37/57)/(39/47)` of the plain work. A quiet walker with a dressing uses the two-minute hold as a proxy for self-care, 28.92 s. The trial treated scalp wounds in ambulances and did not time self-care. `SelfAid` checks the last two ticks and the spent item. |
| Walking again | [Hsu et al. 2019, p. 7, table 2](https://link.springer.com/article/10.1186/s12938-019-0644-3), early ankle fracture rehabilitation and controls, median 0.74 and 1.28 m/s | Use the ratio as `WoundedPace` in movement and traffic prediction. After control the soldier can walk. After dressing they are fit for orders again. This is a game abstraction of recovery. Preserve the injury count and existing fatigue, with a fatigue floor equal to the share lost at stabilisation. |

`TimeToAid` estimates the walk to arm's reach, following the actual exit from a house before counting
any outdoor reach. `RescueCost` asks whether the blood he has left lasts for the way and the first
pressure. A carry asks the same (`LastsTheWay`), because he goes on bleeding while he is carried: he is taken to cover or to a station
only if he gets there in time, otherwise he is dressed where he lies.
Out of cover but with no gun on him, he is dragged there only if lifting (`LiftTicks`) and dragging take less time than the whole
treatment, `CareSeconds`. With a gun on him he is always dragged first, however long the way.

**Sent by the player.** `Request.Fetch`, `Skirmish.AidOrder`: of the squads that are sent, the one that is done with him first (`Person.TimeToHelp`: the way at his own pace
plus `Laws.AidSeconds`, so medics win over riflemen who are little nearer), and in it one person (`Section.SendOne`). He skips the weighing below, because the player has done it.
The way itself stays the covered one. He goes from `Skirmish.LocalReach` off, as far as one goes for a stranger by himself. A squad further away first closes up to half of that
on the road it would take, or to the first spot behind it that no known gun sees (`Person.StopShort`). An ambulance stops within `AmbulanceReach`, out of those sights if there is such a place
(`Person.BesideFor`). A newer order ends it, and so does the first stage of care: then the rule below holds again.
With a known gun on the wounded man and no cover to drag him to, somebody who went by himself turns back. Whoever was sent stays: he treats him where he lies and waits there, flat, while he is pinned.
Another one goes only when he is hit himself. Anybody who treats in the open goes down under fire and stays down until he is done (`Person.React`).
Before the click the sign at the pointer says whether it is a way he wouldn't go by himself (`Skirmish.AidDanger`): the same price (`Person.Weigh` >= 1) for the one who would be sent,
over the road he would take, against the guns on his side's map and the ground his side knows (`KnownFire.Reaches`, `Watches`). Rounds from a gun nobody has reported, which he does count himself, are
left out, because that would tell the player where it stands. An ambulance is weighed for its own road and for the time it stands beside him. It is worked out over several pictures (`LookForAid`), for a new man at once and then every half second.

**Who goes, and when.** One rule, `Person.AidCost`, for a squad's own people and for strangers, indoors and out.
A gun counts as on a man when it can hit somebody kneeling beside him, with no wall, ground or smoke between
(`Person.SeenFrom`): one that headquarters or his own squad knows of (`KnownFire.Reaches`), or one nobody has made out, by the muzzle the last
round at one of them came from (`NoteShot`). A low wall doesn't hide him from a cannon that looks over it. Then nobody kneels there.
While a gun they know of can hit the place, nobody leaves for it. One nobody has made out is weighed in men, as is the way: where the last
round came in t seconds ago the next is due after as long again, so T seconds in its sight, which are the part of the walk it sees and,
if it sees the man, the lift and the drag to the nearest cover, cost H = T / t. `KnownFire.Hits` gives the same for the guns they know of, and the larger counts.
Who is best placed is settled by the straight way, because it is asked for everybody, every tick. Before he leaves cover, a house, a wall or a trench, he weighs the road he would really run
(`Person.SetOutFor`, `Routes.Plan` with the known fire, looked at every `KnownFire.Grain` = 4 m): the straight line from a door to a man behind the house goes through the wall, where no gun sees it.
Whoever leaves a house counts that road twice, there and back to his window. When it costs too much he asks again .7 s later, so he goes as soon as the gun has left or a covered way is open.
Each hit costs one man, for he lies there like the first. Helping saves one fallen man, or `LostPerHit` for a walking wounded one, but only if the
helper isn't hit first, e^−H. Nobody goes when it costs as much as it saves, and up to there the time is divided by what is left of the gain.
So distance, a gun on the door and the wait after a hit are one weighing, with no radius inside the squad. Whoever has set out goes
through with it: it is asked until he is through the door, and out there only when the next man is hit or he is shot at himself. An order into a house
comes first: nobody on his way in turns aside. A man hit in an arm or a leg doesn't wait. `Laws.RefreshSeconds` after the last round
he crawls to the nearest place that gun can't see, if he gets there conscious (`Person.CrawlAway`), and there he works on the
wound himself, at a squadmate's pace, until somebody comes. Where he hasn't crawled, indoors or out, the same work only stops the bleeding (`Person.Tied`): he lies there until somebody helps him up, so nobody gets up again behind whoever cleared the place. "Direct casualty to move to cover and apply self-aid if able" ([TCCC-MP 1708, Care Under Fire instructor guide, pp. 2 and 30](https://www.naemt.org/docs/default-source/education-documents/tccc/tccc-updates_092017/tccc-mp-curriculum-1708/04-igs/2-cuf-ig.pdf)). `CrawlPace` × `WoundedPace` is how fast.
The nearest who may go does, a stranger only when none of the wounded man's own squad is nearer (`Section.HasNearer`), a wounded helper only when nobody fit can,
the leader last. Nobody, a medic no more than anybody else, sets out while he is shot at,
and a rifleman with a shot stays on his target. Only a medic sets out for a routine dressing while either soldier is in contact, even inside a house. When contact returns the rifleman turns back on approach. Hands on, he credits the current tick before breaking off. "Only life-threatening bleeding
warrants intervention during Care Under Fire" ([TCCC-MP 1708, Care Under Fire instructor guide, p. 15](https://www.naemt.org/docs/default-source/education-documents/tccc/tccc-updates_092017/tccc-mp-curriculum-1708/04-igs/2-cuf-ig.pdf)). A walking wounded man marches on and is bandaged at the next halt. Whoever is done within two body lengths of his place stays where he is (`Person.Rejoin`). Whoever can still stop an enemy on foot
fights first (`Person.FightsFirst`): nobody but a medic goes, or goes on dressing a wound he can put down, while an enemy he sees
himself would be on him at a run (`Speed + RunBonus`) before the way and `AidSeconds` are over. `Services` sends medics on foot, like ambulances, only where the enemy can't see. In a house, nest or
bunker everybody inside counts as his own squad, whichever squad he belongs to. A mate outside goes in for a fallen man of his squad, unless
the enemy is in there too: he works from the door and pulls him out (`Person.PlaceFor`), because a nest has no room for one more.
A Hold allows only arm's reach, and for a stranger
nobody opens a town block his squad holds or goes further than `Skirmish.LocalReach`. Work that the helper leaves waits for him.

An interruption before control is secure requires renewed pressure. `AidPriority`
uses only reported seconds. Motion samples the patient's progress within each stage, resetting after control.
The medbay weights its two stages by time. `VeteransChecks.LastChance` follows the same hit from loss of
response through a rescue at 1.25 m or an attempt too late to save the patient. `FieldChecks.Rescue`,
`BehaviorChecks`, `BuildingChecks.RoomCare` and `FactionChecks` cover carries, houses and overlapping providers.
`RoomCareOrders` checks both sides of the time boundary in the house and at the front step.
`BuildingChecks.NestCare` fills a nest with wounded: mates outside pull them out, on Hold they stay, another squad inside helps.

## A falling house

`HouseFall.cs` works out the whole fall when the house gives way. Picture, dust and sound use the same strikes.
The ruin, its cover, the ground it closes and the work of clearing it follow from one heap.

* **How much.** [`Laws.RubbleVolume`](../Assets/Scripts/Simulation/Laws.Soil.cs) scales the volume enclosed by the building (air included) by the fraction in the
  [FEMA field guide](https://portal.ct.gov/-/media/demhs/_docs/leop/fema329debrisestimatingfieldguidepdf.pdf).
  85 m³ for `Farm`, 1,820 for `Slab`.
* **How steep.** `Laws.RubbleSlope` uses the midpoint of the 35° to 45° range that handbooks give for
  [tipped rubble](https://www.engineeringtoolbox.com/dumping-angles-d_1531.html). A handbook value for loose material,
  not measured on fallen houses. The earth thrown up beside a trench lies flatter, 28° at its steepest:
  men step over it, and it is drawn as they walk on it (`Battlefield.Deformation`, `Trenchworks.Bank`). The handbooks give 30 to 45 for earth tipped freely.
* **A blown earth basket.** The same slope from both open faces to the middle of the gap, with half the basket's earth left in it
  (`WallLayout.Heap`). The half, the lean of the baskets beside it (up to 24 cm) and how far the empty one is crushed are **by eye**.
* **How far and how high.** The heap runs out equally far on every side, so its corners are round, and rises
  evenly to a ridge. `Laws.Heap.Ridge` finds the distance at which it holds the volume, `Laws.Heap.At` gives its
  height at any place. `Farm` comes to 1.4 m beyond the walls and 3.6 m high, `Slab` to 5.2 and 8.7 m. Reports on
  [fallen masonry](https://iris.polito.it/bitstream/11583/2818073/1/181216_MANUSCRIPT_debris_ES.pdf) also relate the
  width of the debris to the height of the house.
* **In Fallujah** the rubble lies where it came down (`Laws.Heap.Level`): as deep all over the lot as the debris of what stood
  there, .33 of its height, and only its edge slumps to the slope above, as far outside the walls as inside them. A house
  narrower than that ends in the ridge. Heaped to a ridge, the widest hall of the city would leave a mountain of 35.6 m.
  The towns keep the ridge because their ruins are modelled on it (`Art/district.py`).
* **What the pieces are.** The houses of Fallujah break into panels of 2.1 m, floors along both sides, walls along their length and at
  half their height (`CityFall`). The size of the panels is **by eye**. Broken edges show brick and concrete. Of these
  panels, what is in pieces shorter than a metre comes apart where it strikes: `(1 / 2.1)^(3 − 2.5)` = 69 in 100, by the sizes measured on broken rock
  ("What falls out of a breach"). It lies on the heap as lumps of .2 to 1 m that follow the same law, 2.4 to the square metre, **by eye**.
  What stays whole loses its corners within half a second, as much of them as looks right. A floor shows its steel along one broken edge, 14 mm bars, every other one
  of those a hit deck shows, bent **by eye**. Dust lies on what faces up, so broken edges stay clean. The ground floor's
  stumps (`HousePlan.Stumps`) are the walls that never moved.
* **A vehicle beside it** rolls straight out over the heap (`Skirmish.DriveOut`). A wall its hull grazes where it stands is in
  its way only where it would go in deeper (`Routes.Hits`).
* **On a slope.** The rules take the ground round a house as level with its floor. The drawn heap runs on below that at
  the same slope for 2 m, and the ground cuts it off. On Foundry 65 of 725 houses stand on falling ground where the edge
  would otherwise hang more than .3 m in the air, 1.7 m at most. There some of the drawn foot can be walked through.
* **Who asks.** `Art/district.py` lays the drawn heap and its surveyed cover on that shape, with stumps standing out of
  it and level places cut in to fire from. `BuildingChecks.Heaps` compares the survey of every house with the law.
  `Structure.Spread` closes the ground where the heap is higher than `Laws.RubbleStep` on foot, and an outline of two
  crossed boxes for vehicles. The boxes reach 1 − √(1 − π/4) = .537 of the run-out into its round corners, which covers as
  much of each corner as the heap does. `FieldEngineering.ClearSeconds` takes the volume. A house with a terrace leaves the
  ruin of its model with a roof, because there is one ruin per model.
* **Sinking.** The house comes down as one body and is crushed from below, as in the crush-up phase of
  [Bažant and Verdure 2007](https://doi.org/10.1061/(ASCE)0733-9399(2007)133:3(308)). There the top of a tower
  releases 8.4 times the energy that the storey below can take up. Spread over that storey, the resistance is
  g / 8.4, leaving `Laws.Sinking` as the downward acceleration. A 31 m tower strikes for 2.7 s against 2.5 s in free fall. The ratio
  is of a steel frame. Masonry may take up less, which would bring it at most 6 % nearer to free fall.
* **Going over.** A wall without its floors and a piece that has struck are uniform rods on their foot:
  `θ'' = 3g / 2L · θ`. The same law keeps the front of a tower upright and throws the wall of a cottage outwards,
  because only the height differs.
* **Coming to rest.** A piece keeps its place in the body until it meets the street, a stump or the heap so far
  (`ShotPath.Landing`, so what stops a bullet from above holds up a wall). It comes to rest on its flattest side, or
  against the slope if it is late. The heap grows evenly from the first strike to the last and buries what lies under it.
  Nothing goes below the ground. Where soldiers climb the heap and stand on it (`Stand.way`, .45 m to either side) no
  piece comes to rest, nor does one on the house next door. It looks for another place, and the few that find none,
  2 % of a tower and up to 27 % of a small house, lie inside the heap. `BuildingChecks.SlabsLie` tries it with the measures of all 30 ruins.
* **Whoever stands there.** Nobody is set anywhere. A man comes out over this heap on his feet, at the height it has
  reached under him (`Laws.Heaped`, which the picture asks too). A driver rolls straight on or back until he stands clear
  and can roll a hull's length from there. Tracks come round on the spot first, at their pivot rate, where straight on
  leads nowhere (`Skirmish.KeepOpen`, `Person.Clamber`). Only the foot of a heap may lie in a hull's way, never the ground
  the house stood on. Where walls push a hull that comes round on the spot more than .15 m aside, as much as a worked out
  turn keeps from things, he stops coming round and works out a turn while he can still roll clear (`Person.Slip`). A dead
  man who fell against the hull doesn't hold it there (`RoadUser.Against`), a wounded one does. `BuildingChecks.Flattened` lets 250 houses of both towns fall beside a squad and a tank: no step
  longer than .4 m on foot or .8 m on tracks, nobody shut in, every tank drives off.
* **Its dust** (`FieldEffects.Breaking`, `Fall`). A house is crushed from below, so each length of wall gives off dust in the last three
  metres of its way: as it enters them, on the way through and where it strikes. What the floors press out is one simulated cloud
  (`Tools/blast`, a block of flats). It rolls out around the foot and leaves the middle free, so it starts as a stretch lets go and is that far when the last of it is
  down. Its width goes with the cube root of the masonry's volume, 38.7 m for a cube of 5.9 m of a tower and of 7.6 m of a house, which falls less far. Like every loose cloud it widens with the root of the time and
  thins as it mixes (`Mixes`), and it drifts with the wind. The last floors break on top of the heap, so in the last fifth of the fall
  the same cloud at .6 of its width starts there and covers it. It counts as further back by the height of the heap (`Mote.Behind`), so the
  one around it is drawn over it from any height. Clouds sort by how wide they are at the moment, not by their last picture. A house of Fallujah gives dust of what it is built of
  (`FieldEffects.Fallen`): over its 988 houses the walls, floors and plaster come to 54 % brick, 35 % concrete and 11 % plaster by
  volume, with plaster taken as 2 cm thick. Stirred together, absorption over scattering adds up and not colour (`Laws.Stirred`), which
  gives .41, .37, .28. A round grinds a wall to powder paler than the wall (`Laws.Finer`). That a fall leaves the pieces' own colour is **by eye**. Its pace follows the rules: dense dust of six optical depths is down to one,
  which one sees through, when the dust stops hiding the place from gunners (`Battlefield.DustHides`, 2.4 s for each root of the house's size, 8.9 s for a
  long two-storey one). What is left hangs up to four times as long as the cloud takes to thin to a third. **By eye:** the size and thickness of the dust along the walls, the three metres, the fifth and the .6 on the heap, and the 2.4 s.
* **By eye.** The pace on loose rubble: 1 m/s on foot, .5 for a man it pushes along, 1.5 for a hull. That the heap grows
  evenly in time.

A worker thread does the reckoning, together with the mesh of what stays (`Cascade`). The frame in which the house lets
go only probes the lot and hands over what stood. The house stands still until the worker is done, a frame later and at
most .1 s, in which it would have sunk 4 cm.

Checked outside the player for all 45 houses, 60 pictures a second. No piece goes below level ground.

## What falls out of a breach

What a hit takes out of a wall or a deck of a city house lies below it (`CityMasonry.Breach`). Only the picture knows of it:
the heap is .3 m high under a hole in a wall and .5 under one in a deck, and stops neither men nor bullets.

* **How much.** The hole the rules cut (`Structure.WallHit.Opening`), 1.44 m wide and 1.48 high, times the thickness of the wall (.24 m):
  .51 m³. Through a deck (.20 m) .41 m³. The pieces are drawn until they add up to it, on average to 1 %. Air between them is left out.
* **Which sizes.** Pieces longer than r number `r^−2.5`. Measured on things broken by impact: 2.50 for coal and 2.56 for basalt
  ([Carpinteri and Pugno, table after Turcotte 1992](https://pugno.dicam.unitn.it/NP_PDF/16-M04.pdf),
  [Turcotte 1986](https://doi.org/10.1029/JB091iB02p01921)). None measured on brickwork found. Of a longest piece of .6 m, **by eye**, `(.12 / .6)^(3 − 2.5)` = 45 % of the
  volume is then in pieces shorter than half a brick. They are drawn as a heap at the foot with `Laws.RubbleSlope`, the others one by one.
* **Where.** Each falls freely from its place in the hole onto the next floor, roof or ground below (`√(2h / g)`) and goes sideways meanwhile,
  no farther than the next garden wall or house. **By eye:** up to 3 m/s, most of them slowly, half to each side of the wall, and that doorways stay clear.
  The burst throws a quarter of what it breaks out of a deck back up, up to 3 m over it.
* **The edge.** A wall breaks from brick to brick (25 × 8.5 cm), a deck in lumps of 17 cm, up to 22 cm beyond the box the rules cut or 25 inside it, **by eye** (`Beside` in `City.shader`).
* **Bars.** The steel of a deck is not cut: 14 mm every .20 m both ways, bent down into the hole. Usual sizes for a house, **by eye**.

## A burning house

`StructureFire.cs` asks `Laws.Burning.cs`. All its times are real minutes read as seconds of battle ([Scales](#scales)).
What sets a house alight, and how large the explosion is, stays with the game's own rules.

| What | Law | Source | Function |
| --- | --- | --- | --- |
| A room catches | Heat grows with the square of the time, 1 MW after five minutes | [EN 1991-1-2](https://www.phd.eng.br/wp-content/uploads/2015/12/en.1991.1.2.2002.pdf), annex E.4, medium growth | `Laws.FireGrowth` |
| How hard it burns | What the air through the openings feeds, at most .25 MW for each square metre of floor | the same, E.5 and E.6 | `Laws.VentedFire`, `FloorHeat` |
| How long | 780 MJ on a square metre of a home, .8 of it burns. Full heat until 70 % is gone, then evenly down to nothing | the same, table E.4 and E.4 (8) | `Laws.FireLoad`, `Laws.FireDying` |
| Cover outside burning windows | Each opening radiates its share of the house fire outwards. Add the flux at standing chest height, using the same point sources and .2 radiated fraction as for dry stalks. Leave above 2.5 kW/m². For a new post allow the openings already alight to reach full heat | [ISO 13571:2007, §8.2](https://zakon.isu.net.ua/sites/default/files/normdocs/2-9738-dstu_iso_13571_2012.pdf#page=16) for exposed skin. The window model excludes the back of its wall and ignores other screens | `StructureFire.Radiate`, `Laws.SkinRangeSquared`, `Battlefield.TooHot` |
| Along a storey | .65 m a minute, the middle of .5 to .8 | [Norm for works fire services, table 1](https://dnaop.com/html/55050_3.html) | `Laws.FireCreeps` |
| Up to the next storey | 15 minutes, from window to window | [BRANZ SR32](https://www.branz.co.nz/documents/522/SR32_Facade_fire_spread_in_multi-storey_buildings.pdf) | `Laws.FireClimbs` |
| Down | Only through a floor of boards, once it gives way after 40 minutes | [NBS 9527](https://nvlpubs.nist.gov/nistpubs/Legacy/RPT/nbsreport9527.pdf), plastered joists 36 to 39 min | `Laws.TimberStands` |
| Who has to leave | A deadly dose is reached after 3.1 to 8.2 minutes with the doors open. Everybody leaves the storey and those above it at the first, since the stairs lead through it. Whoever is still there at the second and not on his way out goes down (read off once a second, after three and nine) | [FSRI, part III, table 6.1](https://fsri.org/sites/default/files/2021-07/DHS2013_Part_III_Full_Scale.pdf) | `Laws.Stifles`, `Laws.Smothers` |
| Putting it out | 1.88 × A^.52 minutes for A burning square metres, if there are 61 × A^.57 litres a minute. A crew has one jet of 870, enough for 106 m². A larger fire burns on until it has died down to that | [Särdqvist 1998, figures 50 and 52](https://lup.lub.lu.se/search/files/41506166/Report_7003_digital.pdf) | `Laws.Quenches`, `Laws.JetMasters` |
| What it brings down | Timber after 40 minutes at full heat, brick and stone after 104, the middle of one and three hours, concrete after 180 | NBS 9527, [NIST GCR 02-843](https://nvlpubs.nist.gov/nistpubs/gcr/2008/gcr02-843-1.pdf) | `StructureFire.Stands` |
| The house next door | Flames give 84 kW/m², and wood catches after ten minutes at 12.6. A share φ of a wall of S m² reaches √(S ÷ π × (84 φ ÷ 12.6 − 1)). Flames stand 1.9 × (Q ÷ w)^⅔ − h over a window | [BD 2887, work stream 6](https://assets.publishing.service.gov.uk/media/5c7e3fcd40f0b603ddcf0b2b/WS_6_DCLG_BD_2887__D28V2__286860_Final_work_stream_6_report.pdf), EN 1991-1-2 annex B | `Laws.LightsNext`, `Laws.WindowFlame` |
| How large its picture is | Flames stand as high as the heat to the power .4, as over any fire (`Laws.FlameHeight`), and the smoke over them is as large and as dense as that. At a window .45 of the full size after two and a half seconds, .78 after five | the same as for a burning vehicle | `FireSize` in `StructureFireView.cs`, picture only |
| How high its smoke stands | As high as the heat so far has lifted it, at most 22 m, and darker with the heat to the power ⅔ | Briggs, as over a wreck | `Laws.SmokeRise`, `Laws.PlumeThins` in `RoofSmoke`, picture only |
| Where it leaves once a bomb has opened the roof | Every way out takes its share of what it could feed, 1.4 × A × √h: a window of 1 m 1.8 MW, a hole of 1.44 m 3.5 MW. With one window alight and one hole two thirds leave through the roof | EN 1991-1-2, E.6, as above | `WaysOut` in `StructureFireView.cs`, picture only |
| Where flames stand in a window | Air goes in below, smoke and flames come out above .385 of its height: 1 ÷ (1 + ∛(ρ air ÷ ρ smoke)), 293 K against 1200, as much in as out | the two flows through one opening (Kawagoe), derived here | `Laws.Neutral`, `Blaze` in `StructureFireView.cs` |
| How high its soot goes | As far over the window as its flames stand once the whole house burns, fading out by 1.6 times that, and no further than there is wall | `Laws.WindowFlame` | `StructureFire.Above`, `Settle` in `StructureFireView.cs` |

**Our own rules.** An opening is a window a man can stand at, with 1.2 m of glass. A block of flats keeps the fire
within one flat of 60 m² on each storey, and smoke behind the walls of a dwelling that size. A crew at work on the house carries the
pump and repairs nothing before the fire is out. Timber burns on its whole face, other walls where flames come out.
A house that has burnt out doesn't catch again until it is repaired. Two rows of bags at the windows keep it from
catching from next door. The time in which people leave is on the clock of their own legs, so nobody on his way out is hurt.
Left out: wind and what modern furniture adds.

**Measured** on 26 December, one opening set alight in each model on both maps, nobody putting it out:

| | Heat at most | Out by itself | Left of it |
| --- | --- | --- | --- |
| Farmhouse, two storeys, board floor | 16.2 MW | 81 s (published sum 72 to 108) | 51 % |
| The same with a screed floor, lit below | 8.1 MW | 61 s | 71 % |
| Timber workshop | 12.1 MW | falls after 48 s | — |
| Tower block, one flat on each of two storeys | 15.3 MW | 134 s (119 for one flat) | 81 % |

Six men upstairs and down in an ordinary house were all out after 7.7 to 9.0 s, from large halls after up to 27 s as
the fire crept towards them, and nobody was hurt. A crew that came after 5, 15 and 30 s put a farmhouse out in 5.0, 8.4 and 11.6 s.
Of the 45 models 6 set a neighbour alight. In 15 battles between two computers, 21 minutes on average, 126 houses
burnt, 3 of them lit by a neighbour, never more than 7 at once. Before: 36 s for every house, out in 3 s, nobody had to leave
the building, nothing next door ever caught.

## Still set by eye

The numbers behind flashes, tracers, dust, soot and smoke stand in `Assets/Resources/Field/Tuning.json`. How to turn them and see the result at once is in
[DEVELOPMENT.md](DEVELOPMENT.md#turning-the-pictures-numbers-without-a-build).

| What | Where | Owner |
| --- | --- | --- |
| Family dispersion, lane widths and residual correction | `Laws.Barrage.cs` | Units |
| What a hit leaves on a gun nest, a bunker or an outpost, for the share w of its strength the hit cost: 2 + 8 w torn sacks with their sand within .62 m × ∛(w ÷ the least a roof shows), 1 + 4 w runs of sand, 9 w bags knocked off within .55 to 1.35 m. Under the roof of an outpost the next row holds instead: the shell goes off on the roof. Where and how much comes from the hit itself (`Structure.WallHit`), and repair takes it away | `WorkScars.cs`, picture only | World |
| What a hit leaves on a camp (forward base, depot, clinic, relay), for the damage w the round does: a hole in canvas, boards and roof sheets as wide as in a roof (1.44 m) × ∛(w ÷ the least a roof shows) and none below that. Boards stay whole where it struck within half a metre of the floor. Through the hole one sees the inside of the other walls at a fifth of the light: two metres in, the hole is a tenth of all there is to see, and by eye the cloth lets another tenth through. Then soot as on a nest, up to 9 strips .17 to .34 m wide that hang from the edge, 5 + 24 w rags, bent sheets or splinters within 4 holes. On stacked sacks the same as on a nest. Where and how much comes from the hit itself (`Site.Hits`). It costs the camp nothing, and winning the camp back mends it over the same 20 s | `WorkScars.cs`, `Tears.hlsl`, picture only | World |
| How near a radio must be for a shorter message: 40 m to the command post, 52 to a forward base, 65 to a radio station, 150 from an outpost to its base. By `Laws.Carrier` all four are far inside a clean link | `Logistics.cs`, `Network.cs` | Lead |
| Launcher, 73 mm, blast and unarmoured damage | `Combat.cs`, `VehicleLibrary.cs` | Fire helper with Units |
| Building: tank traps take .2 man-hours a metre and an excavator lifts them for twelve men, a service in a house that stands already takes .55 of the building's hours and one of staff, the second round of sandbags in a house is as much as the first, U.S. tools at a stocked site do 35 % more handwork. The parts are counted on the U.S. models and used for all four armies, every heavy piece takes as long as a concrete wall section, a bladder's hours go by its volume and a lattice mast's by a field mast | `Blueprint.Catalog`, `Blueprint.Effort`, `WorkshopPercent` | Work helper |
| Walking, load, slope, fatigue. Not yet used: the cost of a metre by slope ([Minetti 2002, p. 1041](https://web.archive.org/web/20160730130115id_/http://jap.physiology.org/content/jap/93/3/1039.full.pdf#page=3)) and rest ([Looft and Frey-Law 2020, table 3](https://pmc.ncbi.nlm.nih.gov/articles/PMC8848298/), a shoulder, not a march) | `Movement.cs`, `Posture.cs` | Movement |
| Steering acceleration on foot before speed and stopping-distance limits apply | [`Laws.FootVelocity`](../Assets/Scripts/Simulation/Laws.Stride.cs) | Movement |
| Pace indoors, load on stairs and grades beyond the measured range | `Interiors.cs`, [`Laws.Stairs`](../Assets/Scripts/Simulation/Laws.Stairs.cs) | Interiors |
| Rotating inertia of tracked vehicles, start delay, tracks off the road at .66 of road speed where nobody publishes one, sideways grip in bends (1.9 m/s² on tracks, 2.7 on wheels, 2.6 for how far wheels may be turned at speed), how fast the ZTZ-99A and T-62 reverse and the shared 45° wheel lock. Total resistance estimated by surface class on unpaved ground | `Laws.Drive.cs`, `VehicleLibrary.cs`, `WheelSteer.cs` | Driving |
| The room a hull keeps beside people (0.30 m, 0.26 m once it is stuck among them), parked vehicles (0.35 m) and oncoming ones (0.5 m), and the part of a building or fence that stops it, from 0.3 to 3 m above the ground | `RoadUser` in `Movement.cs`, `Routes.cs`, `CoverMesh.Base` in `Architecture.cs` | Driving |
| Where anybody may stand: hulls by their real outlines, 1 m between two of ours, 0.69 m (a man's width) between a squad's middle and a hull. A squad takes a circle of 3.5 m, 2.6 m for fewer than six people. The nearest free place within 24 m is taken, for a squad within 32 m | `Taken` and `Alongside` in `Orders.cs`, `Fit` in `Routes.cs` | Driving. The metre between hulls and the two circles are by eye. The computer still plans with 3.5 m circles, because its reports don't say how a hull stands (`Taken` in `Commander.cs`) |
| How long a driver works on a hard turn: at most 25 ticks standing still, one glance under way and again after a second, 7,200 places at most, with a line of sight counted twice and a hull check three times a metre driven in mind. How often he tries other roads (four, the first that is free for 200 m), how soon he asks a parked crew again (5 s), how far ahead of him it has to stand clear (20 m), how far an ordered place may move to fit his hull (8 m) and how far the men walk the rest (60 m) | `TurnSearch` and `PlannedTurn` in `WheelSteer.cs`, `RoadUser.LetPast` in `Movement.cs`, `Routes.Fit` in `Routes.cs` | Driving |
| Which design fire a wreck burns like: a car (5 MW), a van (15) or a lorry and a helicopter (20), out of [table 1 of the design fires for road tunnels](https://www.kennisplatformtunnelveiligheid.nl/wp-content/uploads/2025/01/Design-Fires-for-Vehicles-in-Road-Tunnels.pdf#page=3). How that fire divides between the openings, lids, engine deck, tyres and sides of a hull. How fast the black spreads, and that burning fuel takes it up to twice as far downhill | `FuelOf`, `Seats` and `Burn` in `FleetEffects.cs`, `FieldEffects.Craters.cs`, `Crater.shader`, picture only | Effects |
| How much of a wreck's fuel goes up in its first ball of fire: .33 kg of a car's, .6 of a carrier's or a gun's, 1.27 of a loaded truck's, 8.5 with a tank's rounds or a launcher's rockets. How long the wreck burns after that, 37 to 84 seconds | `FuelOf` and `WreckHeat` in `FleetEffects.cs` | Effects |
| The same fuel-fire temperature for other flames and bursts. Ignition, pulses, hot fraction, the duration and scale of muzzle flashes for rifle, marksman, machine gun, mounted gun, autocannon, cannon, open breech, launcher, rocket rack, mortar, Badger and Sokol including its brake. These use the drawn sizes, with no per-weapon candela settings | `looks`, `Gunfire`, `Flash`, `JetLight`, `WreckHeat` and `DrawFire` | Effects |
| Motor trails. The 4.2 s trail film plays over 4.2 × √(1 + size) seconds per segment. Direct fire scales wake radius by √(relative exhaust load), so area tracks the load. Puff and smoke separate at the same LightsAfter as the sound. Wind at release height carries each end by v(h) × Gusts(release, position) × t² / (1 s + t). Width grows as √(1 + film seconds + launch share), where the share falls from 1 to 0 over the first 28 × size metres. The film lies 2.25 times as long along the way as across, what that width comes to at the end, so old puffs are round. Gusts thin and tear it as it ages. Only the glow has a screen minimum (1.5 px across). Size, tint, density and drift are visual estimates from [RPG-7](https://www.dvidshub.net/video/701773/agile-spirit-19-rpg-7-range), [TOW](https://www.dvidshub.net/video/376696/tow), [MLRS](https://www.dvidshub.net/video/705243/multiple-launch-rocket-system-mlrs-live-fire) and [HIMARS at night](https://www.dvidshub.net/video/700478/himars-night-live-fire-exercise-northern-strike-19-slow-motion). | `MotorTrail`, `Plume`, `TrailLife`, `Rope` and `Drifted` in FieldEffects | Effects |
| How large the marks of a fight are drawn: √(s² + (n · a)²) for a true size s, a least size of n arc minutes and a metres per arc minute at this zoom, so 1/1500 of the height of the picture. Up close it is the true size and from far away a fixed share of the picture, with no height at which it ends | `Seen` in `FieldEffects.cs`, picture only | Effects |
| How a shot shows, measured beside public footage: [a machine gun range by day](https://commons.wikimedia.org/wiki/File:RD_25_-_LCT_Marines_Increase_Lethality_During_a_Machine_Gun_Range_(9309116).jpg), [Bradleys firing at night](https://commons.wikimedia.org/wiki/File:3-8_Cavalry_conducts_Bradley_live_fire_training_in_NATO_environment_Highlight_Reel_(994630).webm) and [a tank gun](https://commons.wikimedia.org/wiki/File:B-Roll-_B-Roll-_U_S_Army_conducts_multinational_live-fire_exercise_in_Eastern_Poland_(971785).webm). Only a tracer glows in flight, one belt round in five, and never a marksman's. A round that lands out of our sight still draws its tracer from a gun we see, every 4 m as far as our side sees a standing man on the ground below it, and no further than the last step before any scenery it strikes, with the weapon's own flight time for that length. Nothing shows where it lands. It is as long as its way while a camera's shutter stands open 1/120 s, give or take a third and at least two pixels, 2.5 cm in radius and never less than 2 arc minutes (`Seen` above). It burns red for NATO's ammunition and green for the Soviet and Chinese patterns, 2.4 times as strong by night. A shell adds a bead of its own size, 9 or 13 cm. 45 % of the tracers that strike ground or a wall bounce and sail on for half a second to more than one. A small arm's flash lasts one tick or one picture, whichever is longer, and is at least 9 arc minutes wide. A rifle with a suppressor (`SmallArm.Quiet`, the same as for whoever looks for the shooter) shows three tenths of that and no least width, so nothing of it is left from afar. The smoke of one round is a wisp that hides about a quarter of what is behind it. It takes in air and covers twice the area after 0.11 s, moves on four times as far as it widens to each side ([as every driven cloud](#loose-clouds)) and is gone within a second. Thickness and time go with the root of the flash's size, up to a light cannon. Until 28 December one round hid up to four fifths, stood before the muzzle, and three made a white ball. A light cannon burns off one tongue that stays nearly white for that tick: up to 3.2 m on the twin 23 mm, which is over 3 m on [a BTR-ZD at the range](https://commons.wikimedia.org/wiki/File:BTR-ZD.jpg), and up to 1 m on the single 25 and 30 mm guns. In [a film of the 30 mm 2A72](https://commons.wikimedia.org/wiki/File:103rd_Motorized_Rifle_Regiment's_exercise.webm) no picture shows any flash by day, so that metre is by eye, for legibility and the night. A tank gun's fire is about 4 m wide, like the hull, and is out after a tenth of a second. In the footage it fills two pictures. All of these are by eye, tried in the bench over film pictures. The sizes of explosions don't go by it. A picture counts as 1500 arc minutes high on every display (1345 and 1712 on the two reference ones), so a sharper screen doesn't thin them | `InFlight`, `Leaving`, `Dash`, `Tracer`, `Flash`, `LightCannon`, `Muzzle`, `ScreenHeight` in `FieldEffects.cs` and `FieldEffects.Bursts.cs`, picture only | Effects |
| How a missile leaves a man's tube. The RPG-7 and every other launcher keep the ball of fire behind the tube, 2.3 m across at its widest; in [a photo of an RPG-7](https://commons.wikimedia.org/wiki/File:RPG_(8764978611).jpg) it is about as wide as the man is tall. A Javelin, and with it the four missiles against aircraft, shows a slim flame about as long as its tube ([photo](https://commons.wikimedia.org/wiki/File:U.S._soldiers_fire_a_Javelin_missile_during_Yudh_Abhyas_2009.jpg)), a small pale puff and a [dark missile](https://commons.wikimedia.org/wiki/File:Australian_Army_soldiers_firing_a_Javelin_missile.jpg) with a wisp behind it. When its motor lights is a [published figure](#when-a-missiles-motor-lights) and no longer set by eye | `SoftLaunch`, `Plume` and `Fired` in `FieldEffects.cs`, picture only | Effects |
| Half-percent light cutoff and the six brightest pools by their estimated effect in view | `Lamps.Publish`, `FieldEffects.BurstCandela`, `FieldEffects.BurstLight` | Picture |
| How far soot spreads over a burning hull, four metres from the opening its fire stands in half of it within three seconds and all within a minute, half within thirty seconds where the fire starts small, from the other hatch as well, half as thick beyond that, and paint near the fire burns down to .58 of its lightness. It stays black while the flames stand. From one to four minutes after the hit the soot burns off and leaves rust, bare steel and ash | `Glazing.shader`, `Charred` and `Ashen` in `FleetEffects.cs`, picture only | Effects |
| How hard a wreck's blast pushes on its plates, 260 N s/m² for a ball of fire eleven metres across and more with the root of its width. How many plates come off, 8 to 20, 2 to 7 mm thick and .2 to .8 m across. How hot they start, 950 K, a dull red. Which three burn on for 20 to 60 s, with 30 kW each | `Shatter` and `Torn` in `FieldEffects.Craters.cs`, `Crater.shader`, `Brands` in `FleetEffects.cs`, picture only | Effects |
| The covers of an M1's rounds: 14 kPa under them, so that they climb 5 to 12 m and are back down in 2 to 3 s; 12 mm of steel, 7 cm deep with rim and ribs, 1.06 × 1.74 m. The pressure bows them 5 to 11 cm, the fall bends one corner 8 to 22 cm, and they come to lie on either side. The gas under a thrown turret: 1.2 MPa, .55 to 1.45 of it from one to the next, chosen so that the middle throw keeps the 22 m it had. A ring of 2.16 m under eleven tonnes for all, because a wider ring carries more turret. Lever 3 to 23 cm. Of a blow .15 comes back, and plate rubs on plate with .3 | `Shatter` in `FieldEffects.Craters.cs`, `Toss` in `FleetEffects.cs`, picture only | Effects |
| How much of a hull burns: all of it, but no more than its fire feeds with .45 MW a square metre, what a burning car gives. An aircraft's tail and wings hold nothing that burns. The most dust left on a line of sight through a shell's cloud, 4 optical depths a second after the burst and a third less each second. How much dust a splinter or a parting wall knocks loose, .6 of a full cloud | `Bed` in `FleetEffects.cs`, `sheer` in `Tools/blast/pack.py`, `Loosen` in `FieldEffects.Bursts.cs`, picture only | Effects |
| How a ball of fire cools: white for the first quarter of the time it burns, then by the same factor in equal times to dull red at .85 of it, a third sooner at its rim. How far its seams share the glow of the folds beside them, .8, and how much the large folds stand out | `cool` in `Tools/blast/pack.py`, picture only | Effects |
| How a loss runs its course. Seven in ten of what carries only fuel or freight just catch fire at the engine deck or a tyre, and every other hull with rounds in it has them roar out of the hatches one after another instead of bursting. Of the fuel that does burst half goes up and the rest to the sides within a fifth of a second, and soot closes over each gush once it has burnt. The fire that stays spreads from the first opening to the last place in four seconds. It never burns evenly from end to end: a fire travels and burns hard in one part at a time ([Stern-Gottfried and Rein 2012](https://doi.org/10.1016/j.firesaf.2012.06.003)), here a quarter of the hull each way, once through in 63 s, while the rest keeps an eighth of its flames. Each place dies down to a quarter and flares up again for a second or two. When most of the fuel has gone, .12 of the fire stays in the openings until the small one takes over. The film's smoke rises at the pace gravity gives a cloud of its size, 1 ÷ √size. The smoke of a wreck is half as pale as an engine's, and nearly twice as thick. A hull that only stopped smokes black for most of a minute and then as a thread. How long a burning scrap glows after it lands, 1.5 to 4.5 s | `Slow`, `Roars`, `Burns`, `Gush`, `Seats`, `Surge`, `Stand`, `Smoulder` and `Brands` in `FleetEffects.cs` and `FieldEffects.Bursts.cs`, picture only | World |
| How thick the ring of dust round a hull is that blows up, .2 of a full cloud on bare ground, for a hit it survives as well, less on streets. It starts at the outline of the hull | `Wreck` in `FleetEffects.cs`, `HullStrike` in `FieldEffects.cs`, picture only | Effects |
| How much of a shell's hole comes down in lumps: a fifth, seven litres each on average and up to a third of a metre across, so 113 for a howitzer's round. The hole is the one of the rules, 1.85 m of radius for each unit of a charge's size, as a bowl a metre deep. Lumps leave at 48 to 82° and 4 to 10.5 m/s for each root of a metre of that radius. The ring of dust round it, .2 of a full cloud, reaches one and a half times as far as the cloud's own foot | `Earthfall` and `Blast` in `FieldEffects.cs`, `Skirmish.HoleRadius`, picture only | Effects |
| How a roof takes a bomb. The pieces that fly up are together as large as the hole in the rules (1.44 m square for a mortar's bomb, and with the size of the burst for others), half as much again slides after them within two and a half seconds, and battens are .15 of it. Tiles are 11 to 34 cm across, slabs up to 42, strips of sheet up to 90 long. They leave at 3 to 8 m/s, 44 to 84° steep, for a burst of size 1, and with the root of it. How they fly, come down on the pitch, slide and leave the eave is plain mechanics with one number by eye: friction of .35, since a tile that only lay there (about .6) would stay on a roof of 24°. The dust out of the windows and the door: a cloud 3.9 m wide for a burst of size 1 on the roof and 5.7 for one in a room, which rolls out and hangs before the wall | `FieldEffects.Roofs.cs`, picture only | Effects |
| How the shade of a house lies in a cloud: the mean of four places over .36 of its width along the line of sight, read through its middle when it is small and by the film's own depth from 12 m across. How much smoke hides a fire from a fold: what lies within about a sixteenth of the picture round it | `Burst` and `Broad` in `Weather.shader`, picture only | Effects |
| How the earth lies round a crater: its cover is 1 − e^−thickness, 1.3 at the lip and up to 5.3 in a ray, falling with the sixth power of the distance between the rays and the square along the strongest, and nothing beyond 2.6 radii | `Crater.shader`, picture only | Effects |
| How turf breaks round a hole: sods of up to about 90 cm and 12 to 22 cm thick, grass on top and bare earth from the rim down. Half of those thrown clear lie with their earth up | `Slabs` and `Sod` in `FieldEffects.Craters.cs`, `Crater.shader`, picture only | Effects |
| What is seen of a bomb on its way down: a dark streak as long as it falls in the 0.075 s the eye sums, covered for the share of that time the bomb is there, so about a tenth for a mortar's at 90 m/s. By eye are only its size, 12 cm by 70, or 2.9 m for a rocket | `Falling` in `FieldEffects.cs`, picture only | Effects |
| What a burst throws up when it strikes something: the dust and the pieces are those of its material (`FieldEffects.Made`, `Under`), as many pieces as a shell breaks out of a wall. A metre of sandbags torn out of a wall gives six lumps of 7 to 16 cm and two small clouds. A burst on something dug in gives as many for the width of its hole, and boards for the share of it that is timber: half in a camp, a fifth in a bunker, none in an open nest. A bomb on a hull shakes it and skims off metal like a shell of its size. Away from the ground a burst starts as a soft cloud as wide as its film (`FieldEffects.Blow`) and goes on as the cloud in the next row. | `FieldEffects.Targets.cs`, `Splintered` in `FieldEffects.Roofs.cs`, picture only | Effects |
| What flies when a burst takes away wire, tank traps, an earth cell, a roadblock, an observation post or a net: so many pieces to the metre in the sizes and colours of its parts (`FieldEffects.Scatter`). Cloth falls at 3 m/s² instead of 9.8, leaves at 2. A long piece on the ground is straight and at most 18 cm wide. A bullet in a trunk shakes 4 or 5 sprigs out of the crown, a mortar bomb 37. | `FieldEffects.Targets.cs`, picture only | Effects |
| How much dust the air under a rotor holds before it takes up little more, 0.00001 kg/m²/s of flux, and how much a full ring hides: about nine tenths of the ground 20 m out, next to nothing in the middle | `Downwash` in `FleetEffects.cs`, picture only | Effects |
| What a hit leaves on a helipad's mat: a mortar bomb blackens 2.03 m around it, as on the ground, and tears the sheets out of .52 of that. Every other hit, and several on one spot, in proportion to what the rules count for it (`DeckHits`). How far the torn ends and the loosened sheets stand up | `DeckWear.cs`, picture only | Helicopters |
| How much ground a gram of a vehicle's dust covers, 12 m² and the same for all. The tone of dust on sand, salt, loam and streets | `RoadDust` in `FleetEffects.cs`, `Earth` in `FieldEffects.Bursts.cs`, picture only | Effects |
| <a id="loose-clouds"></a>Smoke and dust that a hit or a shot leaves in the air draw in the air around them. Each cloud widens as √(1 + t/τ) and thins as its picture grows, 1/(1 + t/τ), since nothing more comes into it. What is hot in it climbs four times as far as it widens to each side ([Scorer 1957](https://doi.org/10.1017/S0022112057000397)), a cloud half of earth half as far. It drifts with the wind at its own height (`WindShare`). τ is 1 s for a mortar's bomb and goes with the root of the size, so .6 s for a light cannon's round, and .23 s for the smoke of one shot out of a 25 mm barrel (so .11 s out of a rifle's), by eye beside a [US Marine Corps film of a 25 mm gun](https://commons.wikimedia.org/wiki/File:LAV-25A2_Firing_25mm_HEI-T.webm): a flash in one picture, and after two seconds a cloud three times as wide that has torn in two. How dense it is at first goes with its depth, and so with the size of the burst. Rounds that strike one wall within 1.5 s and 16 scales of each other (2.8 m for a light cannon, 7 m for a mortar) feed one cloud. Its heat adds up, and a thermal is as wide and as high as the fourth root of its heat, so the nth is n^¼ as large, climbs n^¼ as far and starts n^-½ as dense. In the test pictures one light cannon round makes a cloud 2.7 m wide and about 4 m high after half a second (3 by 4 m in that film), three rounds 5.4 m and about 8 m after three seconds (several metres, up to 10 m), and seven seconds after a burst the view is clear. The rounds of one burst sweep the same ground, and the nth finds 1/n of the loose dust | `Mixes`, `Deep`, `DrawBurst`, `Blown` in `FieldEffects.Bursts.cs`, picture only | Effects |
| Earth that a burst throws up, set beside US Army footage of a round landing in dry ground (Commons, African Lion 26, 1005708): spikes for .33 s, a dark cloud of four fifths smoke to one fifth earth for 1.6 to 2.6 s, longest at its foot, pale dust out to 11 times the size of the burst for 2 s. Under a hull that is struck three soft clouds, thickest in the middle, for 1.1 s | `Upheave`, `Rattle` in `FieldEffects.cs`, picture only | Effects |
| What a struck house looks like, set beside a house blown up in a US Army film (San Pietro, 1945), where the dust hides the house within half a second, is still thick at three and hangs on after that. Four clouds of the wall's own dust roll out of the hit (`BeatOut`), one of them half smoke, and as much less as the burst is smaller than a mortar's: what 25 mm shells beat up is white in the film above. Plaster dust there is .93 to 1.05 times as bright as sunlit ground, 1.4 on the side to the sun. The game's, from above, comes to .95 and 1.16. After a shell more comes down every wall that shows and is near, .35 s later, and lies along its foot once the pieces have had time to fall, √(2h/g) (`Wrap`). A light cannon's cloud is larger than its burst alone would make it: a power of two thirds runs through the 25 mm round and the mortar's bomb as measured on their two films. They widen and thin by the law of [loose clouds](#loose-clouds) below, and what falls out of them takes them to 1/e in about four seconds for a mortar's bomb, and with the root of the size. The fire stands on what was hit for one picture before the dust hides it. A wall that already stands in dust takes no more. A house that comes down does it on all sides at once, as wide as its own film, so the heap is hidden and clears (`Fall`), as at the felling of Radio Network House, Christchurch. The sizes of the clouds are by eye against those films | `FieldEffects.Roofs.cs`, `Fall` in `FieldEffects.cs`, picture only | Effects |
| When a cloud of dust is over: after four times the time in which it thins to 1/e, when a fiftieth of it is left, or as soon as its film has only specks to show (.94 of its length). In a burst's own picture that changes 99.9 % of the pixels by less than 4 steps of 255, and a quarter less has to be drawn | `Thin`, `Roll` in `FieldEffects.Bursts.cs`, picture only | Effects |
| How the wind swells and drops, .72 to 1.27 of its mean. The height of a window's glass, 1.2 m, which also lets in the air for [a burning house](#a-burning-house). No picture of smoke is pushed over further than it is high | `Gusts` in `FieldEffects.cs`, `Glass` in `Laws.Burning.cs`, `Blaze` in `FieldEffects.Bursts.cs`, picture only | Effects |
| A full fire at a window: its picture is .37 to .45 of the size of the filmed fire and its smoke 2.2 times as dense. The smoke over a house ends 22 m up. A hole in the roof lets through as much as a window of its size, and its flames stand three quarters of its width under it | `WindowFire`, `WindowSoot`, `RoofColumn` in `StructureFireView.cs`, picture only | Effects |
| The smoke over a wreck is followed to 2.6 times the height of its picture, about 70 m over a tank. The bigger picture is whole from .72 of the height of the smaller one, comes in while it grows to 1.5 times and runs 1.9 s apart from it. The smoke starts to climb out of the picture two seconds after the loss | `MostPlume`, `PlumeJoins`, `PlumeLate` in `FieldEffects.Bursts.cs`, `Stand` in `FleetEffects.cs`, picture only | Effects |
| How far a tank's shell kicks the view when it bursts in the middle of it: .19 m, about 3 pixels of a view 60 m high and 8 of one 25 m high. Everything else follows from it: the kick goes with the charge, the cube of a burst's size, and dies away towards the edge of the picture. **Camera shake** on the Effects page turns it off. A dart, cannon fire or a missile on armour doesn't move the view at all: the hull itself moves by 1 to 15 cm, and a jolt would hide that | `Shake` and `HullStrike` in `FieldEffects.cs`, `Settle` in `FieldCamera.cs`, picture only | Effects |
| How a falling house kicks the view: once, at its main landing (the thud the ear hears, `FieldAudio.Landings`). Energy = built volume × 300 kg/m³ × g × half its height; 4 MJ or more gives the whole kick of a tank's shell, less in proportion, a corner counting .4. The density and the 4 MJ are set by eye, as one scale for every house | `FallCharge` and `Thud` in `FieldEffects.cs`, picture only | Effects |
| The smoke and dust of a firefight: one rifle shot is 1 and others go with the cube of their flash, a round into a wall raises 1.3 and one of a mounted gun 4. What falls within 3 m and 2 s becomes one cloud for 12 s, what a street of 14 m gives off in 12 s hangs over it for a minute. The local cloud is as dense as 0.25 · amount^0.6 (at most 2.5), so that the smoke of a window behind the house stands over its roof within four seconds, and the street's as 0.05 · √amount (at most 1.6), so that a house under fire stays in sight and only a long fight veils a street. What hangs there is the end of a puff's film (2 to 2.55 s), dense in the middle and torn thin at the rim like the smoke in the Fallujah film at 36 to 41 s; a fresh bank is solid up to its edge. The wind bends dust over only for as long as its film has run (`PlayOnce`), and that slows while it hangs, so it thins out as a cloud and not as a streak. A launcher counts 12, one that only pushes its missile out 2. What a round knocks loose is spikes of earth or plaster for 0.67 √size s and one puff on a picture 1 to 1.6 m wide, which begins where its film is soft at the rim (2 s), doubles its area in 0.4 s and thins by as much, and loses its dust to 1/e in 1.1 s; for a larger round width and times go with the root of the spikes' size. So one rifle round shows for about a second, and what still hangs after two is the firefight's cloud, beside [a wall under fire in Fallujah, 2004](https://commons.wikimedia.org/wiki/File:Second_Battle_of_Fallujah,_mosque_firefight_and_house_searches.ogv) (at 476 s), where the dust still hangs after two. On a hull it is seven parts the dust that lay there and three parts soot. Whoever fires out of a room blows one puff of smoke and dust out of the opening with every burst. Whatever a blast drives along runs through its film as r·t / (1 + r·t/2), so it shoots out and then hangs. A tank gun sweeps the ground for some 8 m ahead, and that dust thins to a third in 3.5 s. All by eye, beside the footage named above | `Hang`, `Gather`, `Powder`, `Spurt`, `Roll` in `FieldEffects.Bursts.cs` and `Blow` in `FieldEffects.cs`, picture only | Effects |
| How long a lost vehicle burns: from 63 to 75 s after the loss the big fire gives way to what lies in the hull, which flames for some four minutes, dies down until the eighth and then gives off a fifth of its smoke for the rest of the battle. The last 64 are kept. From a view 60 to 200 m high its column is followed to 5 times its picture instead of 2.6. The hull itself stays until it is salvaged and then fades over ten seconds, as bodies do | `Left`, `Smoulders`, `Landmark` in `FleetEffects.cs`, picture only, `HullAlpha` in `FieldView.cs` | Effects |
| A rocket that strikes a hull without going off (one guided missile in 15, and every one that glances off): it gives the hull 2.4 kN s, 12 kg at 200 m/s, .3 of that when it glances off, with half the picture of one that bursts and no fire. A heavy hit of any kind leaves a mark on the part it struck, the last eight on a hull. Out of one that went in comes dark smoke for 4 s. A round that bursts on the ground within 7 m of a hull throws earth over it, less the further off it lands | `Knock`, `RocketPush`, `Scorch`, `HullStrikeSize`, `Smoulder`, `Shower` in `FieldEffects.cs`, picture only | Effects |
| How a house falls: 9 m of a long one go together and the next part .13 s later, a wall starts .08 rad out of true, .12 of the speed of a strike turns a piece over, half the loose fittings come off the front at up to 1.1 m/s. Pieces lie up to .35 m high where people walk and 1 m on what stands there. The bank outside the walls takes .9 s | `HouseFall.cs`, `Cascade` in `Breakage.cs`, picture only | World |
| Soot round a burnt window: at least half a metre up, .94 thick over the head, .74 to .42 on the glass, .85 beside it, there after nine seconds of fire. Washing right in front of such a window is black after 2.5 seconds and gone after 3.5 | `Thick`, `DrawSoot` in `StructureFireView.cs`, `Washing` in `FieldEffects.cs`, picture only | Effects |
| How a bombed roof looks round its hole. The hole is the one of the rules (`Structure.WallHit.Opening`), its row ends vary by 5 cm. Tiles are missing .1 to .46 m further, broken rafters reach in by .12 to .62 m, bars and torn sheet by up to .5 m, soot goes 1.8 m from the middle and about half as far again in streaks. Whatever stands on the roof, is less than 2.6 m across and on average thicker than .4 m goes whole or stays whole. The pieces lie there after `Laws.FallTime` | `RoofHoles.cs`, `Glazing.shader`, picture only | World |
| What being overrun looks like. Five of the twenty seconds alone in a base, and somebody has stopped its generator. From six to nineteen seconds one thing after another comes off the stacks, twelve to a stack, each .7 s in the air and lying .9 to 3.6 model metres from the middle of its stack, on the floor of the site or on the open ground beside it | `Site.Runs`, `SpilledStores` in `SiteLook.cs`, picture only except that the lamps go out | World |
| Who and what shows through a house, a tree or a shrub: everybody our side sees whose place in the picture lies at least 1.5 to 2.5 m behind what is drawn there, so sandbags, kerbs and parapets don't count, nor does the twig beside him. A tree stays whole, trunk and crown, from every height. Whoever is in a house shows only when something else stands in the way: in his own the opening shows the man himself. He shows as a line one point wide in the unit sign's colour, .65 of it by day and .5 at night, half that where a turret stands before its hull, with a shade of .35 outside it and nothing inside. It comes and goes in .3 s and with the figure's own fading. In a picture higher than 45 m men have none, and vehicles none above 100 m: there the unit's sign says it. Whoever falls there turns grey and is gone after 10 s. Tracers 2.5 times as wide as in the open, flashes as far as 2.2 times their fire | `ThroughHouses.cs`, `ThroughHouses.shader`, picture only | Effects |
| How much dust a boot raises | `Scuff` in `FieldActivity.cs`, picture only | Effects |
| Whom a rifleman shoots at: the nearest, with .68 of the squared distance for the man he already aims at and .45 for one he saw shoot at him in the last 1.2 s. Holding on to the present choice keeps him from swinging to and fro ([Graham, section 9.7](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter09_An_Introduction_to_Utility_Theory.pdf#page=10)). What stands out draws the eye less when there is a task ([study](https://pubmed.ncbi.nlm.nih.gov/21861683/)), but nobody measured the seconds or the weights | `TargetScore` and `NoticeFire` in `Combat.cs` | Fire |
| How many squads the computer thinks a town needs | `TownOrders.cs`, `Strike.cs` | Odds helper |
| What a squad averages of its top speed on the way to an attack, 76 %. Everybody else asks [How long a march takes](#how-long-a-march-takes) | `Commander.Mustered` and `Due` with `MarchPace` in `Lift.cs` | Odds helper |
| When the computer's march has stalled, 70 s without getting closer, and how long it tries to hold a stop, 150 s from the first squad in while no second is marching in | `Stalled` and `HoldCheckpoint` in `Commander.cs` | Odds helper |
| Prices, rounds carried, roof-gun movement, set-up and pack times of mobile artillery | `VehicleLibrary.cs`, `VehicleMounts.cs`, `Company.cs`, `Production.cs` | Units |
| How far a gunner's wrists and elbows may bend, how fast he steps after his gun, slumps when hit and opens his hatch. How soon a passenger's sway dies down, how fast he grabs the rail and how long he keeps it. How far one who is hit bows and leans, and where his hands drop | `CrewView.cs`, picture only | Soldiers |
| How large the aiming marks of the M157, the 1P87 and the Chinese sights are and what the Chinese ones look like (nobody publishes it), the exit pupil of the M157 at 1x (11 mm), of the M145 (10 mm, no official public page found that gives it) and of the other scopes without a data sheet, the tint of a sight's glass, the .05 s it takes to follow the eye off its axis, that .4 of a weapon's kick moves the eye against its sight and over .15 s because the cheek lies on the stock, and that a telescope's fine marks are drawn twice as large | `Art/sights.py`, `SightGlass.shader`, pictures from the eye |
| An attack on a house or a trench: how near fire may pass our own people (20 m) and how far it moves aside (15 m), 3 m between men and between the places of a trench, 8 m of room beside the run, and the waits of 2, 3, 8, 16 and 150 s. How far out they start: for a trench 45 m, up to 75 ([measured](#attack-on-a-trench), 30 to 60 m make no difference), for a house 9 to 36 m, best 17, behind smoke 26 | `Assault.cs`, `Suppress.cs` | Trench attack |
| When a town counts as held (a minute) and two armies as even (a twentieth of the goal), and how long the lens takes down to the winner's camp | `BattleReport.cs`, `Camp.cs`, report only | Interface |
| The look back from the report: it begins a minute before a place changed hands, ends ten seconds after that and runs eight times as fast as the battle did. Where a unit stood is kept every two seconds. Its way of the last half minute stays on the ground, a hit for six seconds. By day 40 % dark ink lies over the field so the signs stand out, at night none. When the place changes hands its ring takes the new colour, doubles in width and glows 20 % inward, and settles over the ten seconds | `Review.cs`, `Traces.cs`, report only | Interface |

### Never tune on a single battle

A change of 0.1 % in one number moved the score of a Town Control game by 369 ± 27 points, a change of 20 % by
782 ± 117 (648 games, `084b318b4`). Compare paired starts from both seats on both maps and give the error with the mean.

## Rates of fire

The U.S. Army rates below supply class proxies. They do not establish M7 or M250
performance. [National equipment](ROSTER.md) supplies each feed, mechanical speed
and rifle trigger preference. All rates are rounds per minute.

| Source | Feed in the manual | Sustained | Rapid or maximum effective | Cyclic | Barrel change interval, sustained / rapid / cyclic |
| --- | --- | --- | --- | --- | --- |
| M4 series, [FM 3-22.9, 2008, table 2-1](https://www.benning.army.mil/infantry/DoctrineSupplement/ATP3-21.8/PDFs/fm3_22x9.pdf#page=39) | 20 or 30 | 12–15 | 45 semiautomatic, 90 in three-round bursts, 150–200 automatic on M4A1 | 700–900 | — |
| M249, [TC 3-22.249, 2017, §§2-1, 8-18 to 8-21](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/4BEFBB3D-7A12-4E22-97A6-50E841CF90C3-1495568587177/tc3_22x249.pdf) | 200 | 50, 6–9 per burst, 4–5 s between | 100, 6–9 per burst, 2–3 s between | about 850 | 10 / 2 / 1 min |
| M240, [TC 3-22.240, 2017, table C-1](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/D3E3917D-68D2-47D2-A0DD-F423C9F5338F-1493731899844/tc3_22x240.pdf#page=152) | [100 on M240B, FM 3-22.68, 2006, §3-1](https://www.benning.army.mil/infantry/DoctrineSupplement/ATP3-21.8/PDFs/fm3_22x68.pdf#page=108) | 100, 6–9 per burst, 4–5 s between | 200, 10–12 per burst, 2–3 s between | 650–950 | 10 / 2 / 1 min |
| M2, [TC 3-22.50, 2017, §§8-19 to 8-23](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/A736EED1-595B-4049-B7B5-1E0261D8E478-1495566423695/tc3_22x50.pdf#page=118) | — | under 40, 6–9 per burst at 10–15 s intervals | over 40, 6–9 per burst at 5–10 s intervals | 450–600 | — |

The Army’s [TC 3-22.9, 13 May 2016, §§8-18–19](https://cdn.ar15repository.com/wp-content/uploads/20230809215631/fm3229-2016may-rifle-carbine.pdf#page=136)
gives both semiautomatic rates. Use 15 for slow singles and 45 in contact. Where a
soldier has to suppress it calls for bursts (§8-21). So riflemen fire three rounds at
a time and 90 a minute while an area order is fresh or a contact has ducked, and go
back to 45 when the order settles, like the guns. Pairs, the five-round sweeps after
that and panic fire are game drills. Riflemen sweeping or in cover finish their string
within the near-fire refresh interval, then watch for the balance.

The [M249 text, 16 May 2017, §§8-18–21](https://gunlib.app/docs/M249_FN_Minimi-1777594040375.pdf?v=20261108041848830#page=100)
and appendix disagree. Follow chapter 8. Even there the examples and average cannot
all hold at once. Seven rounds every 4.5 seconds would already exceed 90 per minute.
Use the published rate and burst band, then solve for the pause. Every machine gun but
the M2, on foot or mounted, opens at its rapid rate and settles to the sustained one, so
its load lasts the fight. `Settled` says when: an area order after its eight-second
opening, a crew answering whoever shot at it after as long, and aimed fire once the man
in view is no longer new and stays where he is. Whoever breaks cover or has just turned
up gets the rapid rate and the longest string. Forecasts of a fight use the sustained
rate. Strings vary across the band, except on a tripod gun, which keeps to the middle of
it. Finish a short belt in one pull if it still fits the band. Use cyclic speed for the
opening mounted sweep, stopping to lay on each new bearing (TC 3-22.50, p. C-6, swinging
traverse). The M2 always fires 75 per minute, so its 6–9 rounds come every 5–7 s, the
quick end of §8-21. That choice, applying the rates to truck mounts and the order’s
eight-second opening are game choices. Starting stores still count three minutes at the
sustained rate.

For `n` rounds at rate `r`, `FireClock` budgets `round(60 × ticksPerSecond × n / r)`
ticks. Subtract the elapsed whole ticks of the last shot. The remaining milliseconds
go to the flash and sound. A reload overlaps that pause. The slower clock wins.
Time is unscaled. The 4× and 10× conversions apply to distance alone. Rifle range
still selects the drill. Round three minutes at the nominal rate up to sixes for stores.

### Feed and barrel times

The [U.S. Army Reserve, *Army Reserve Marksman*, FY20 Q2, qualification FAQ,
5 Dec 2019, p. 11](https://www.usar.army.mil/Portals/98/Documents/Marksmanship/ARM_FY20-2.pdf?ver=2020-01-02-085219-327#page=34)
gives the original rifle allowance of 5 s and the 10 s allowance adopted for both
weapons to accommodate a belted M249. Both include a change of position.
For a game estimate of handling alone, subtract the corresponding drill limit.

| Feed | Position allowance | Change before → after |
| --- | --- | --- |
| Magazine | [Army Reserve, FY19 Q4, p. 7, drill H](https://www.usar.army.mil/Portals/98/Documents/Marksmanship/ARM_FY19-4.pdf%3Fver%3D2019-08-01-175503-907#page=7), 2 s | 2.4 s (marksman 3 s) → 5 − 2 = 3 s |
| Belt | [U.S. Army, TC 3-22.249, May 2017, §D-32](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/4BEFBB3D-7A12-4E22-97A6-50E841CF90C3-1495568587177/tc3_22x249.pdf#page=159), 3 s | 5 s → 10 − 3 = 7 s |

The drills are separate. Subtracting their limits assumes the tasks happen in
sequence and gives no measured average. The [current loads](ROSTER.md) separate
magazines up to 45 rounds from belts of 50 or more. Use the selected feed even
if a delivery arrives during a change.

Each round uses `1 / (rate × minutes to service)` of a barrel interval. A denominator
of 2,000 represents all four fractions exactly. At one, add 3 s at the next feed stop
and keep the excess. A linked secondary gun stops after its burst. The [U.S. Army
Infantry School, *Infantry*, July–August 1982, “The New Squad Automatic Weapon System”,
PDF p. 6](https://www.benning.army.mil/Infantry/Magazine/issues/1982/JUL-AUG/pdfs/JUL-AUG1982.pdf#page=6)
gives that upper limit for an M249 barrel change. We use it for the whole family.
A belt plus service still takes 10 s. Fixed barrels share the interruption as a
game proxy. We have no cooling curve, passive recovery or M2 barrel schedule.

### Tank loading

A fresh crew's next load takes the nearest whole tick to 60 × ticks per second
divided by rounds per minute. Use the midpoint of the published vehicle range.
The Abrams already draws a handling time in ticks between six and seven seconds.
See [each tank's data](ROSTER.md#main-ammunition) and the handling notes above it.

A human loader keeps the same clock. The extra half-cycle after the ready rack in
`4fdc235b5` was an estimate. We have no separate rate for the Abrams reserve rack
and no evidence of a 50% step after the second T-62 round. The existing delays for
a wounded loader or return from the hatch remain separate.

At the first round outside the carousel, the three-man crew must load by hand.
The [2A46 family data](https://topwar.ru/amp/17156-otechestvennye-tankovye-orudiya-125-mm-gladkaya-pushka-d-81.html) and
[Type 99 comparison, PDF p. 28](https://acikerisim.bahcesehir.edu.tr/server/api/core/bitstreams/0ca1e192-5532-4fc4-9506-0df3c03d7c8b/content#page=28)
both give 1–2 per minute for manual loading. Use the family midpoint, 40 seconds.
These are proxies for the T-90M and Type 99A. The game infers carousel contents
from current stock, so replenishment can restore the ready cycle. The separately
stocked tube missile has its own delay. No tank shell is fetched for a missile.

At 100 game metres, 20 full stocks per vehicle, stationary, unhurt, no resupply
during each run. Time the intervals between the first and last shots using
`StageShot` and the actual remaining stock. Rates exclude acquisition and include
every intervening load. The three-minute column counts shots starting at time zero.

| Tank | Ready / total | Ready rpm after | Reserve rpm after | Full stock rpm before → after | First 3 min rpm before → after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Abrams | 18 / 42 | 9.21 | 9.21 | 7.13 → 9.21 | 8.25 → 9.35 |
| T-90M | 21 / 37 | 7.02 | 1.50 | 6.55 → 2.66 | 7.67 → 7.00 |
| Type 99A | 22 / 41 | 9.02 | 1.50 | 7.13 → 2.67 | 8.33 → 7.67 |
| T-62 | 2 / 40 | 4.00 | 4.00 | 2.61 → 4.00 | 2.95 → 4.00 |

### Autocannon bursts

[U.S. Marine Corps, NAVMC 3500.16A, 2012, 0313-M242-1006, pp. 8-22–23, steps 5–8](https://www.marines.mil/Portals/1/NAVMC%203500_16A%20PT%202.pdf#page=23)
puts an observation and correction between three-round bursts. [MCWP 3-14.1,
1997, pp. 3-18–20, §3010](https://www.globalsecurity.org/military/library/policy/usmc/mcwp/3-14-1/mcwp3-14-1.pdf#page=45)
shows a two-word observation and allows omission. Neither supplies a pause in seconds.
Assume one such report every burst and use the mount’s existing settling time for
correction. This is the shared pause for ground and air mounts.

The [ZU-23 service manual, part I, §10.4, p. 176](https://tksu.ru/upload/iblock/080/y0slbx921b2lyoh04t7ex3udhqwfci7p/ZU_23_2.pdf#page=176)
gives 5–8 rounds per barrel. The MT-LB uses twice the midpoint, 13 rounds per
uninterrupted burst. The alternating barrels fire seven and six, trading the
extra round on the next burst. Both stop when the [ready belts](ROSTER.md#main-ammunition)
run out. A top-up changes only the reserve. Ground autocannons otherwise keep three rounds.

The three gunships fire ten. The [AH-64 operator's manual, TM 1-1520-238-10, p. 4-10](https://apachehelicopter.tpub.com/TM-1-1520-238-10/css/TM-1-1520-238-10_271.htm)
has a burst limiter on this gun and speaks of 50 rounds as an ordinary setting. Ten is our choice, about one second of fire at 625 a minute,
so that the crew corrects before the next. The rate, the round and what it does are unchanged.

A burst knocks the gun off by one kick a round, and until the next round the mount brings it back:
all but a twentieth within its settling time `T`. With rounds `t` apart, `q = exp(−3 t / T)` of a kick is left, and before round `n + 1`
the gun is off by `(1 − qⁿ) / (1 − q)` kicks (`VehicleGun.Climb`). The second round is as before. The old sum of
`n` whole kicks had no settling in it: the tenth round of a burst went nine kicks wide. At 625 a minute it is now 1.5,
at 330 it is 1.1 and at 200 it is 1.0. Machine guns keep the whole sum, which was fitted to belts.

Pods have nothing to load, so between two ripples there is the same report and correction as between two bursts
(`CannonPeriod`), where there used to be the six seconds in which the BMP-3 loads its 100 mm gun. A ripple is four rockets,
two from either side, a game choice: the nose is on the target for about 2.6 s of a run.

`VehicleGun.CannonPeriod` adds whole ticks to the last round at the mount’s cyclic
rate, that round’s nominal flight to the aim distance, the [two-word report](#radio-timing)
(0.96 s rounded up to 20 ticks) and settling (5 ticks). The flight clock already takes
map metres. No second range conversion or time scaling applies. Actual obstructions
and unseen impact positions cannot affect this estimate.

| IFV rounds/min while ready, before → after | 30 m | 100 m | 200 m |
| --- | ---: | ---: | ---: |
| U.S. | 67.29 → 90.00 | 31.58 → 83.72 | 17.91 → 78.26 |
| Russia, China | 67.29 → 102.86 | 31.58 → 94.74 | 17.91 → 87.80 |
| Rebels | 67.29 → 445.71 | 31.58 → 410.53 | 17.91 → 380.49 |

These are `VehicleGun.Sustained` estimates against `8b1d06a28`, excluding acquisition
and replenishment. The old clock averaged 22 pauses. `BehaviorChecks.SustainedFire`
checks all twelve new estimates against the actual burst and next ready tick.
On the 1,000-round bench below at 30 m the new handling times took the U.S. rifle
from 44.13 to 43.18, the rapid squad gun from 91.88 to 90.50, the medium gun from
98.85 to 96.00 (rapid 180.45 to 172.17) and the roof gun from 37.95 to 37.57.
The measured squad gun stayed at 50 and the marksman at 15.

### Onboard belt changes

The truck's 45-second handover moves stock. It used to double as the delay
between autocannon feeds. An empty feed with stock on board now ends the burst
and starts the gun's own change. The next shot waits for the longer of the change
and the burst pause. A delivery neither fills a partly used belt nor cancels a change.

- [Bradley, FM 7-7J, Appendix B](https://www.globalsecurity.org/military/library/policy/army/fm/7-7j/Appb.htm)
  gives 12 minutes when the cans are empty. Initial upload takes about 15 minutes.
  Topping up before empty is quicker, but the game only changes empty feeds.
- [ZU-23, 2024 equipment review](https://topwar.ru/240529-nuzhna-li-modernizacija-zu-23.html)
  gives 30 seconds for one box and charging. Assume both boxes change in parallel
  on the [MT-LB conversion](ROSTER.md#main-ammunition).
- A mounted machine gun with onboard spares keeps its 60-round feed and the
  seven-second belt estimate above. Secondary guns, air mounts and the two
  180-round IFV loads have no separate reserve in the game. There is no
  intermediate change for one continuous feed.

Same [full-stock test](#tank-loading), 100 game metres. Cyclic rates describe
rounds within a burst. No comparable three-minute test was found for these
vehicles. The BMP-3 and ZBL-08 run out after 112.45 s, leaving the rest of
the three minutes silent.

| Vehicle and published rate in rounds/min | Ready / total | Full stock rpm before → after | First 3 min rpm before → after |
| --- | ---: | ---: | ---: |
| [Bradley M242](https://weaponsystems.net/system/1508-m2%20bradley), 100 or 200 cyclic, high selected | 300 / 900 | 73.86 → 25.93 | 84.00 → 84.00 |
| [BMP-3](https://weaponsystems.net/system/344-BMP-3), [2A72](https://weaponsystems.net/system/534-30mm%202A72) 300–330 cyclic | 180 / 180 | 95.51 → 95.51 | 60.00 → 60.00 |
| [ZBL-08 ZPT99](https://www.armyrecognition.com/focus-analysis-conflicts/army/defence-security-industry-technology/analysis-chinese-made-armoured-infantry-fighting-vehicles-are-based-on-russian-technologies-tass-12807161?highlight=WyJjaGluYSJd), 2A72 family proxy, 330 cyclic in game | 180 / 180 | 95.51 → 95.51 | 60.00 → 60.00 |
| MT-LB [ZU-23-2](https://weaponsystems.net/system/116-ZU-23-2), 2,000 cyclic for both barrels | 100 / 500 | 120.97 → 159.68 | 113.00 → 149.67 |

For the ZU-23-2 the sources give practical figures of [200](https://weaponsystems.net/system/116-ZU-23-2),
[up to 300](https://topwar.ru/240529-nuzhna-li-modernizacija-zu-23.html)
and [400](https://www.armyrecognition.com/archives/archives-land-defense/land-defense-2023/belarusian-army-trains-supernumerary-teams-on-how-to-operate-zu-23-2-mzak-2k20-air-defense-guns). The full-load result is lower. It includes four
changes and the observation between bursts. We have no matching test conditions.

### Sustained rate

`Person.Sustained` and `VehicleGun.Sustained` estimate rounds per second after aiming,
including the last partial pull and handling outside its pause. The rifle estimate
assumes spaced singles in a measured pair. The 1,000-shot rapid medium-gun run includes
two barrel changes. `BehaviorChecks.SustainedFire` compares exact whole service cycles,
including how long the change shows and when the gun can fire again.

## Hits, burning ammunition and wrecks

Picture only. No rule reads any of it.

**A round.** It brings mass × speed to the plate and all of it goes into the hull. `Laws.Round` holds the rounds behind
the recoil table. A solid tank round is lighter and faster. In flight it weighs 4.6 kg at 1,575 m/s
([M829A1](https://en.wikipedia.org/wiki/M829), 120 mm), 4.85 kg at 1,700 m/s
([3BM42](https://en.wikipedia.org/wiki/125_mm_smoothbore_ammunition), 125 mm) or 3.86 kg at 1,680 m/s
([3BM-6](https://en.wikipedia.org/wiki/U-5TS), 115 mm). These are one common round per gun, not the newest. The speed falls with
distance as in the [plate law](#kinetic-rounds-and-armour). The push acts at the point that was struck, through the same law as recoil.
Brakes and friction can work for a quarter of a swing of the springs. What they can't hold in that time slides, v² ÷ (2 μ g).
A round that armour stops shoves the hull just as hard as one that gets through.

One 125 mm solid round, 1.5 m up, vehicle standing with its brakes set on a road. The hull end is the farthest corner.

| Vehicle | From ahead before | Now | From the side before | Now |
| --- | --- | --- | --- | --- |
| Abrams, 69 t | 0.64°, 3.8 cm | 0.16°, 0.8 cm | 1.93°, 6.5 cm | 0.33°, 1.0 cm |
| Bradley, 29 t | 1.57°, 9.4 cm | 0.38°, 2.0 cm | 4.55°, 13.4 cm | 0.73°, 2.0 cm |
| BMP-3, 19 t | 1.94°, 11.1 cm | 0.62°, 3.0 cm | 6.80°, 19.2 cm | 1.43°, 3.7 cm |
| Pickup, 3 t | 14.6°, 53 cm | 4.45°, 14 cm | 42.5°, 71 cm | 9.94°, 15 cm |

A 30 mm round moves a BMP-3 by a millimetre. The aerials take the same change of speed at their foot and swing on for longer.

**Rolling uphill.** Tyres and tracks turn by the way along the road, which is the way on the map × √(1 + grade²) (`SlopeLength`). The grade is
that of the plane fitted under all the wheels, taken in the direction of travel. That is 0.5 % more on a 10 % slope and 4.4 % more on a 30 % one.

**Warheads and blasts** keep the shares of `HitImpulse` they had, **by eye**: 0.5 for a missile or rocket, 1.5 for a heavy
blast under, on or beside the hull, 0.3 for a light one. The mass of a missile alone would be far too little, and what its charge adds isn't looked up here.
A missile that Trophy stops in the air counts as a light one, from the side it came from (`NearBurst`).

**Burning ammunition.** Propellant that leaves upwards at the gas speed of the recoil law presses the hull down by
charge × 1,430 ÷ mass in m/s, spread over the time its jets roar in the picture. Behind blow-out panels only the ready rounds burn (Abrams, 18),
elsewhere all that the gun can carry. For the Abrams that is 97 kg. Each jet tips
it back by up to 0.8° and presses it down 6 cm under the vent, then it comes up again. For a T-90M it is 209 kg and the hull goes down 8 cm, to its stops. A BMP-3 goes down
3 cm. A turret that is thrown kicks the hull with its own momentum, and does so again where it comes down. Its eleven tonnes are **by eye** (`TurretTonnes`, the same ones that say how high it flies), the speed is the one it is seen to leave with.

**A broken spring.** The roller or wheel nearest to the hit loses its spring and sinks by what the spring carried, g ÷ (2 π f)², at the most to
the stop. The rest of the hull follows as on uneven ground. It stays that way.

**A disabled vehicle** keeps its speed when the drive fails. Each tick it brakes at the lesser of the emergency limit and
gravity × soil grip at its loaded contact pressure. A broken track drags its side around, limited by the normal steering acceleration,
moving turn rate and the angular speed about a stationary inner track (speed ÷ half gauge). The collision step can stop it sooner.
The picture uses the first repair point. Preparing the straight run takes its share of the belt length, then the crew draw the links
back around the wheels. This split is a visual estimate and leaves the repair time unchanged.

**A wreck that was driving** brakes on its last speed. In 40 battles 191 of 360 vehicles were moving when they were lost, 83 of them faster than 4 m/s.
The rules leave it where it was hit, so the picture lets it slide 30 cm at the most, the room drivers keep around it. Rolling out for real, 1.2 m from 4 m/s on a
road, needs a change of the rules.

## Vehicle recoil

A firing animation uses the momentum at the mount. The simulation still decides when a gun fires and where its shot goes.
The mount impulse in kN s is (projectile mass × speed + gas mass × gas speed) × transmitted fraction / 1,000.
Inputs are kg and m/s. Use charge mass as a proxy for gas mass. [SAAMI, pp. 1–2](https://saami.org/wp-content/uploads/2025/03/Gun-Recoil-Formulae-2018-07-9.pdf#page=2)
describes variable gas speeds. The fixed 1,430 m/s proxy comes from the 4,700 ft/s approximation in
[U.S. Army, Technical Notes on Small Arms Design, p. 44](https://www.forgottenweapons.com/wp-content/uploads/Books/Technical%20Notes%20on%20Small%20Arms%20Design%201968.pdf#page=44).
Applying this to vehicle guns is an estimate. No mount impulse here was measured.

Use 5.4 kg for the Abrams ([120 × 570 mm ammunition table, M830 row](https://en.wikipedia.org/wiki/120%C3%97570mm_NATO), 5.4 or 5.5 kg),
also a proxy for the T-62, and 5.66 kg for the two 125 mm guns ([T-72 survey, ammunition](https://thesovietarmourblog.blogspot.com/2015/05/t-72-soviet-progeny.html)).
Other charge masses in the vehicle rows and the fractions transmitted through brakes, supports and open breeches
are **by eye**. Guided rounds sharing a gun exit skip the cannon kick. Rocket rack flex uses a small estimated
impulse at the rails. Incoming rounds use [their own momentum](#hits-burning-ammunition-and-wrecks).

Divide the impulse opposite the bore by laden tonnes to get the velocity change. With the brakes set, the ground
can hold up to μ g Δt of the horizontal change. Use one limit for both axes, with μ from `Laws.Grip` at the
vehicle and Δt the outward travel time (60 ms by eye for rigid mounts). At rest, a held level shot gives
angular speed J hₜ / [m (k² + h²)] in radians per second. The cradle is hₜ above the contact plane, the mass
centre is h above it, and k is the pitch or roll radius of gyration. This is the
[parallel-axis theorem](https://openstax.org/books/university-physics-volume-1/pages/10-5-calculating-moments-of-inertia)
with [angular impulse](https://openstax.org/books/university-physics-volume-1/pages/11-2-angular-momentum).
Apply the vertical impulse and any excess horizontal impulse about the mass centre. A rolling or pivoting hull
uses that free response throughout. The original ride springs damp pitch, roll and heave.

For braked slip at peak speed u the display moves by u (Δt + u / μg) / 2, assuming uniform acceleration then
deceleration. Ease back to the unchanged simulation position over one suspension cycle. This visual return is
**by eye**. On dry paving the level Abrams peaks at 0.60° and returns through −0.20° in the spring calculation.
For comparison [ARL-MR-186, figures 14 and 16, pp. 15–16](https://archive.org/details/DTIC_ADA285517/page/n24/mode/2up)
gives 1.21–1.66° pitch and 2.62–3.32° roll magnitude on a stationary, level LAV-105. Those are HITPRO simulations
of a different vehicle. Physical firing-trial validation is **unchecked**.

| Model | Earlier | New visual reference |
| --- | --- | --- |
| Abrams | 49 cm slide | 27.9 cm from [M256, recoil system](https://www.inetres.com/gp/military/cv/weapon/M256.html). The M830 reference uses the [Army data sheet, p. 152](https://wiki.w9cr.net/images/6/68/TM_43-0001-28_Army_Ammunition_Data_Sheets.pdf#page=152) and [2021 MAS handbook, p. 116](https://www.cpeae.army.mil/Portals/94/MAS/Documents/MASHandbook_2021.pdf#page=116). |
| T-90 and Type 99, T-62 | 49 cm slide | 30 cm by eye. [125 mm ammunition, 3OF26 table](https://en.wikipedia.org/wiki/125_mm_smoothbore_ammunition), used as a proxy for both 125s. [U-5TS, OF-11 speed](https://weaponsystems.net/system/887-115mm%20U-5TS) and estimated 18 kg. |
| Infantry carriers | 26 cm for all primary guns, latest departure wins | Independent 30 mm and 100 mm clocks. [2A72, ODIN description](https://odin.t2com.army.mil/WEG/Asset/2A72_Russian_30mm_Autocannon) gives a 335 mm maximum. The ZBL uses that as a proxy. [30 mm table, 3UOF8](https://en.wikipedia.org/wiki/Shipunov_2A42), [BMP-3 low-pressure round](ROSTER.md#holdfast-national-roster), [GD 25 mm, p. 2](https://www.gd-ots.com/wp-content/uploads/2017/11/25mm-Bushmaster.pdf#page=2) and [23 mm catalogue](https://sentinelgloballtd.com/en/catalogue/medium-calibre/). The small 25 and 23 mm displacements and 100 mm return are by eye. |
| Pickup and light armour | 12.7 mm diameter factor | [Modern Firearms, B-32 row](https://modernfirearms.net/en/cartridge/12-7x108-2/) as the heavy machine gun proxy. The open SPG mount has a small residual kick by eye. |
| Batteries | Horizontal kick and extra scripted barrel pitch | Actual elevation from the mission. The [122 mm sheet, p. 1](https://www.msm.sk/app/uploads/2024/02/msm-tech-listy-122mm-d30-tisk-ok.pdf#page=1), [155 mm proxy, p. 126](https://www.ssb.gov.tr/storage/img/turkish-defence-industry-product-catalogue1788522671.pdf#page=126) and [120 mm M933 cartridge table](https://man.fas.org/dod-101/sys/land/m933.htm) are class references. The 120 mm entry uses cartridge weight as an upper estimate. The floor mortar stays seated. |

Barrel travel is a separate mechanical limit. The same smooth outward and return motion runs on direct and indirect guns.
The outward fraction of 9%, return times, 68 cm howitzer and 18 cm turret mortar travel are by eye. An automatic gun
finishes the cycle by the next nominal shot. No rate, damage, accuracy, shell or ammunition rule reads the visual law.

### Radio whip response

Measure the free length L once from the diagonal of the upright shaft's mesh bounds.
This is a small overestimate from the rod thickness. The first bending frequency of a
round cantilever is ω = 1.875104² × (d/4) × √(E/ρ) / L² in radians per second.
See [MIT 2.002, §7.2, equations 7.11–12](https://ocw.mit.edu/courses/2-002-mechanics-and-materials-ii-spring-2004/9aebe9fc6669d928aa716a5033cc9c9f_lab_1_s04.pdf#page=10).
The [MGS solid fibreglass rod sheet, p. 1](https://mgs4u.com/wp-content/uploads/2019/10/Fiberglass-Solid-Rod-Technical-Properties.pdf#page=1)
gives 4 million psi of flexural modulus (27.58 GPa) and density 1,900 kg/m³.
This material is a proxy. The effective solid diameters of 10.5 and 12 mm and decay
rates of 3.8 and 4.6 per second are **by eye**. They represent two different flexible
sections including their spring bases, independent of the thickness used for visibility.

On firing, the lag at the tip is opposite the horizontal change in base velocity.
Use the first bending mode's tip participation of 1.566 and divide by length to
get angular speed. See [Erturk, §2.2.1, equation 2.38](https://vtechworks.lib.vt.edu/server/api/core/bitstreams/0f30ee74-ab3e-4aa3-911f-e98bd5eb3feb/content#page=52).
Use the same damped solution as the suspension. Incoming hit strength, the coupling
to body lean and the bus mast's folding hinge keep their earlier visual calibration.

## Soldier motion

**Size at the overview transition.** The source is the four national `Line` and
`DistantPerson` meshes, in metres. At frame one of the shared standing clip,
measure the skinned rifleman with his pack at unit stature for each dress cut.
For each cut, `Individual.Width` is the mean over the four armies of the dressed
width divided by that army’s overview width, rounded to 0.001. The overview
mesh already includes the rifle and pack. Its unscaled front-to-back span
matches the standing figure within 1.2%, so only personal stature scales that axis.
Recheck these ratios when replacing the meshes or changing the standing pose.

This comparison started at `084b318b4`. Rows 3 and 5 link to the current calculations. Movement owns
the path and physical effort. Animation reads actual displacement, including during turns and stops.
Keep a calculation in the view while only the picture uses it. If a rule needs it too, put it in
the relevant `Laws` family through `BattleMath` and have both call it. The existing posture clock stays in `Posture.cs`.

| Quantity | Today | Formula and source | Then |
| --- | --- | --- | --- |
| 1. Step length, cadence and ground contact | `Performer.Advance` retimes the recorded stride to match speed and stature. `Bear` uses contact marks and limits time in the air by eye. | With speed `v` in m/s, standing hip height `L` in m and gravity `g`, use `Fr = v²/(gL)`. [Alexander & Jayes, 1983][similarity] give the scaling principle. In humans [Kram et al., 1997, table 1][transition] measured a walk–run transition at 1.98 m/s, mean Fr 0.45. | Use one stride calculation for both feet. Select the closest take at the measured speed, then adjust its cadence and contact time together. Check 1.3 and 1.5 m/s walking and 3, 4 and 5 m/s running. Review differences over 10% before changing a take. |
| 2. Lean in a start, stop, bend or drag | `FieldView.Perform` already measures acceleration in `Trend`. The take supplies the bend of the back. `Trunk` adds aim, flinch, breathing and equipment motion. | On level ground the mean support force tilts from vertical by `atan2(a,g)` in the direction of horizontal acceleration. In a steady bend `a = v²/r`. [di Prampero et al., 2005, fig. 1][sprint] and [Taboga & Kram, 2019, eqs. 2–4][curve]. | Compare the angle from the supporting foot to the centre of mass with this prediction. Review deviations over 3° before changing a take. The trunk can bend independently. For a drag subtract the force on the hands from the force the ground must provide for the same acceleration. Until that pull is measured, keep the drag take. A man can lean back even at constant speed. |
| 3. Recoil | [Free recoil](#free-recoil) drives `Kick` per weapon. The launcher response and shoulder spring are **by eye**. | [SAAMI, 2018, pp. 1–2][recoil] includes “the bullet … and the propellant gases”. For a conventional firearm, free recoil speed is opposing momentum divided by firearm mass. Shoulder movement also depends on how the weapon is supported. | Measure the shoulder and bipod response separately from free recoil speed. |
| 4. Breath and tiredness | `Motion.Effort` is fatigue. `Trunk` advances a local phase at `1.6 + 2.6 × Effort` rad/s, about 15–40 breaths/min by eye. `FieldActivity` listens for the exhale. | Minute ventilation (L/min) = breaths/min × tidal volume (L/breath). [Nicolò et al., 2017, “Respiratory frequency as a marker of physical effort”][breath] distinguish the two components. Pulse and ventilation alone cannot give the phase. | Movement supplies reserve (0–1) and, once calibrated, breathing phase or cumulative breaths. Chest motion and exhale sound read that same phase, including after a pause or reveal. Keep `Motion.Effort` until then. |
| 5. Orienting and startle | [When a man reacts](#when-a-man-reacts) gives the delays for `Hear`, `Shy` and `Jolt` from each perceived cue. | [Goossens & Van Opstal, 1997, table 2][orient] measured head onset at 236 ± 57 ms for sound and 275 ± 37 ms for light. [Oude Nijhuis et al., 2007, table 1][startle] report “about 60 ms in the neck muscles” for acoustic startle. | For a voluntary turn, head leads trunk and pelvis, then feet, as in [Khobkhun et al., 2021, fig. 3][turn]. Never reveal a hidden source. |
| 6. Change of posture and turn | `Person.Settle` and the body already share `Posture` at 20 ticks/s. `Sunk` gives the intervening height. | `max(change ticks, turn ticks at destination)`. The six changes and three turn rates come from the [take timing study below](#posture-timing). | Retain the shared clock and height curves. Flag differences over 20% with the start, load and endpoint. No timing change in this review. |

### Stepping over the fallen

`Performer.RememberBody` records the last drawn joints and pack once per frame. The radii in metres
cover about 95% of the mesh samples. `Beside` looks for room for the heel, midfoot and toe.
`Pass` uses `Swings` with the usual leg acceleration limit to time the lift and descent.
At 135° of knee flexion the hip-to-ankle distance is √(thigh² + shin² + 2 thigh shin cos 135°).

[Sensors 24 (2024), table 1](https://doi.org/10.3390/s24113387) measured mean lead-toe
clearance of 10.2 cm over a 15 cm obstacle. Using 10 cm at unit stature for either foot over other
heights and under load is an extrapolation. Soldier animation estimates the 135° fold limit,
0.55 rad knee turnout, 0.88 m hip ceiling at unit stature and 2 cm landing margin by eye.

Whether he steps over at all is a matter of time. On his way into a house `PassVehicle` takes the way round only while the extra
metres cost less than `OverSeconds`, the two seconds set by eye for which `StepOver` lets him cross. The search keeps clear of
everybody who lies within `Routes.DetourRange`, 32 m, as he sees them all. On a march he never steps on anybody and reports the way blocked.

### Getting off a vehicle

`FieldView.VehicleStep` reads the rider's signed `Motion.Transit` and the carrier's existing
`PassageTicks`. The start is the numbered bench from `TryPassengerSeat` on an open bed,
or the approach to the sill inside a closed hull. For a vertical drop of h metres from the
modelled lip, free fall from rest takes √(2h / `Shell.Gravity`) seconds, limited to the passage
time less one tick. On a truck the rendered freight bounds set the space for a boot, including
the sole ahead of the ankle. A narrow aisle sends the rider along the bench at its measured
height. The knee rotates about the hip-to-ankle line when it would intersect the cases.

At a closed IFV roof, `Lintel.Bend` uses the door mesh height. In the hull's vertical plane
the waist-to-helmet vector spans h metres up and d metres out. Reducing h to the available
height a requires a forward turn of acos(clamp(a / √(h² + d²), 0, 1)) − atan2(d, h).
`Performer.Stoop` lowers the hips for any remaining overlap at the helmet or either pack
corner and solves the knees back to the boots. Allowing one metre of rise per metre clear
of the door is an animation estimate. The passage clock stays the same.

Each bench gets half the landing, based on `Skirmish.BodyGap`. The next passenger on that
side waits for the previous one to travel a body width at the reported speed, less the elapsed
gap between starts. At most one recovery interval can go to waiting. The picture uses
√(2 × ankle height / gravity) as a time scale, capped at a quarter of the non-falling time.
Three of those intervals cover waiting, bending on both feet and the step away. Using an
ankle height for the dip, this division of time and the seated reach are **by eye** (soldier
animation). The walker stays at the doorway until `Profile.LandingTicks`. Half a passage is
reserved for getting down, with a minimum of 12 ticks at 20 Hz. That allows 0.20 s to crouch
and about 0.40 s to fall from a 0.80 m sill. The split and crouch time are **by eye** (movement).
The normal start law applies from rest at landing. Ropes have their own descent clock.

On supply trucks, the gate opens as the squad gets up. Within a squad, the closest occupied
row goes first, with slot order breaking ties. `VehiclePlates.TailgateWalk` measures each seat's
distance along the bed to the hinge from the exported markers. The earliest release is
`RiseTicks + ceil(distance / (AisleSpeed × Step))` ticks after the squad reserves its exits.
The 0.35 s rise and 1.2 m/s aisle pace come from the animation, **by eye**. The gate and
the free space below it can delay release further. Escape from a wreck skips the aisle queue.

### Step checks

One stride goes from one footfall to the next **on that foot**. At stride frequency `f` in Hz and
contact fraction `D` for one foot, steps/s = `2f`, step length = `v/(2f)`, contact time = `D/f`.
At rest, stop advancing the stride. Use one value of gravity, currently `Shell.Gravity`.

- **Walking.** [Donelan & Kram, 1997, table 1][walk] give stride length divided by leg length
  of 1.26, 1.54, 1.74 and 1.89 at Fr 0.1, 0.2, 0.3 and 0.4 in Earth gravity. Contact fractions
  are 0.66, 0.64, 0.63 and 0.62. Interpolate within those measurements, then divide speed by
  stride length for `f`. Use Fr 0.45 as a reference when blending the gaits.
- **Running.** [Gray et al., 2021, p. 2379][run] fitted `f = 0.026v² − 0.111v + 1.398` and
  `D = 0.004v² − 0.061v + 0.50` to ten men at 3–8 m/s. At 5 m/s this gives 2.99 steps/s,
  1.67 m per step and 0.198 s on the ground. Use these as checks on unloaded takes. Between
  walking and 3 m/s use the measured take contacts. Applying a track fit directly to loaded
  soldiers or inventing a reference leg length would add unmeasured assumptions.
- **Load.** At 1.5 m/s with a 22 kg rucksack, [Krupenevich et al., 2015, p. 994][ruck]
  found “Stride length decreased 1.3%”. At a mean 3.34 m/s, [Silder et al., 2015, table 1][vest]
  measured contact times of 0.24, 0.25, 0.25 and 0.26 s with 0, 10, 20 and 30% of body weight
  added. At 2.7 m/s, [Willy et al., 2016, table 2][loaded-run] found 2.2% shorter steps
  and 6.3% longer ground contact with a 15 kg vest. Compare at matching speeds and loads. Avoid charging for load twice when Movement already reduces speed.

### Shoulder launchers

Soldier animation owns the pose in `SoldierHands.SeatTube` and the carry and exchange in
`LiveContact`. Read the grip, support, shoulder, cheek, eyepiece, muzzle and sling from the
issued model in metres. For a shouldered tube, its origin is the posed pupil minus the rotated
eyepiece offset and 77 mm of eye relief. The latter is the shared animation fit, not an optical
specification. On a cradle grip the shoulder dips by `atan2(max(0, sleeve top − shoulder seat),
lateral arm offset)` in the weapon frame. The sleeve is the 79 mm radius from `Art/soldier.py`
at the widest build. With a low handle the tube and shoulder share 43° of relative roll.
The wrist, elbow, roll and neck angles are fitted to the meshes by eye. Check both detail
levels for sleeve, chest and helmet intersections and the four sides of the open muzzle in
`InfantryChecks.PropSockets`. The empty follows `y = y₀ − Shell.Gravity × t² / 2` until floor
contact. Exchange uses the launcher's existing reload interval. The last removal ends halfway
through that interval and only the owner's view knows when no spare remains.

On his back the light launcher lies where the bake finds it touching the pack (`lying` in
`Art/rockets.py`). The sling's pull 12 cm above its middle is **by eye**, and so is where his rifle
hangs meanwhile: 20 cm below the chest joint, 10° muzzle down. How far that stands off his front is measured.
Its sling, 26 mm wide and 10 cm out round his neck, is **by eye** too.

The empty tube falls as a thin rod of half length h with k² = h² / 3 (`Fall` in `LightTube.cs`, picture only).
The hand holds it c off its middle, so while the fingers open it starts to turn at g c / (k² + c²), the
[parallel-axis theorem](https://openstax.org/books/university-physics-volume-1/pages/10-5-calculating-moments-of-inertia)
again. Then it falls freely. The low end strikes without a bounce and keeps its
[angular momentum](https://openstax.org/books/university-physics-volume-1/pages/11-2-angular-momentum) about that end,
and gravity adds ¾ g cos θ / h. From .9 m the low end strikes at 18° (AT4), 23° (RPG-26) and 30° (PF-89), calculated.
The .1 s the hand takes to open is **by eye**.

For a rifleman's light launcher, `LauncherSpec.UnslingTicks` sets the time before aim settles.
`LiveContact.DrawLight` reads the fraction from `Motion.TubeDraw`. It splits the draw into
slinging the rifle, reaching back, bringing the tube round, reaching to the sight and back,
then shouldering it. The existing sling, grip and shoulder transitions give
2 × 0.55 + 3 × 0.40 + 0.30 = 2.60 s at 20 ticks/s. This is an animation estimate by
Soldier animation, without a measured drill time. The tube stays on the back until the
first reach finishes. Before the tube reaches his hands, an interrupted draw starts over.
Ducking with it in hand leaves the soldier at the start of the shoulder movement
(`LauncherSpec.InHandTicks`). The last 0.30 s is shared by the pose and the
rule. He must aim again and the reload still has to finish. Moving off with the
squad or changing to the rifle puts the tube back on the pack.

During the draw the rifle hangs at the vest's `Chest/Rifle` or `Chest/RifleShirt`
socket. The support hand brings the tube round the left shoulder above the rifle.
The path, including the 135° wrist roll, is an animation estimate scaled by arm and
glove lengths. The sights stay folded within 56 mm of the sling point. The RPG-26
on Russian pack 5 needed the most room in a mesh sweep at 2 mm intervals.

`ShoulderLight` turns the chest about the tube axis while the sight stays on line.
The extra turn is clamp(28° − existing turn, 10°, 15°). The modeller's 2° sweep
found 10° cleared the steady holds on all 24 packs. In the transition from a report
to personal aim, the U.S. shoulder strap still touched at 22.7°. A 1° mesh sweep
needed up to 5° more, giving 28° rounded up. Recheck both directions of the draw
and the falling tube against the rifle, arms, helmet and pack when sockets change.

### Posture timing

The animation lab used 120 figures per change on `b3c69be6a`. Its target was the time from
the order to a barrel within 2° of the target and less than 1 cm of muzzle travel per tick.
These targets come from animated figures. Several early takes missed them.

- **Take targets,** [`ChangeTicks`](../Assets/Scripts/Simulation/Posture.cs) in `d60c811bd`.
  Stand → kneel 16 ticks (0.80 s), kneel → stand 14 (0.70 s), kneel → prone 20 (1.00 s),
  stand → prone 24 (1.20 s), prone → kneel 26 (1.30 s), prone → stand 36 (1.80 s).
- **Turn targets,** same lab, `TurnTicks` and `Pace`. Round the shortest absolute turn divided
  by 15°/tick standing, 11°/tick kneeling or 5°/tick prone. Add two ticks standing or kneeling.
  A 90° turn takes 8 ticks standing or 10 kneeling. Tracking below 8° costs zero, a threshold
  set **by eye** in `23dedbb32`. The height curves in `5f31c7f24` follow the median take.
- **Turns against measured ones.** [Khobkhun et al., 2022, table 1](https://doi.org/10.3390/app12115474) had
  20 young adults turn on the spot "as fast as they could whilst still feeling safe". Amplitude over
  duration was 97°/s at 90°, 74°/s at 135° and 79°/s at 180°. The table above is about four times as fast.
  Only a man who aims or is alert has to keep to it. Any other plays the take at its own pace
  (`Round` in `SoldierMotion.cs`), 134° in 0.58 s, still three times as fast as measured. The takes set that.
- **Head in a turn.** The same table puts the peak speed of the head at 1.28, 2.05 and 2.19 times
  that mean, 1.84 on average. Our calm turn runs at 228°/s from 10% to 90%, so `HeadSpeed` is 420°/s. The ratio
  is carried over to a faster turn, which nobody measured. It stays below the 780°/s median of vigorous
  voluntary turns of the head in [Grossman et al., 1988](https://doi.org/10.1007/BF00247595).
- **Quiet watch.** In [Soldiers Conduct Dismounted Patrol](https://www.dvidshub.net/video/22428/soldiers-conduct-dismounted-patrol)
  the wall guard holds his sector through two views (0:10–0:17), and the patrol keeps looking
  down the road over several strides (1:07–1:13). In [urban training](https://www.dvidshub.net/video/57781/soldiers-conduct-urban-environment-training-b-roll)
  the rifle stays in the opening from 2:53 to 3:00. These clips show head direction, not eye movement.
  The view samples 4–7 s for a stationary look and 2–4 s on the move, with twice the usual
  head turn time on a quiet glance. These are visual estimates. A contact, sound or order overrides a glance.
  At a window, the USMC Fallujah sequence (2004, 5 frames/s on the comparison sheet)
  shows the head lift over the stock while the barrel stays up. When watching a report, the cheek
  comes off and back once at the end of the same look. Each motion uses the shoulder time,
  with twice that time above the sight (visual estimate). The head returns for direct aim.
  Resting breath keeps its existing amplitude against the sill, with effort restrained as before.
  At rest the step starts at 95% of the rig’s 1.1 rad head turn. From centre, the existing head
  response reaches that in about 0.34 s, close to the [mean delay of foot rotation after gaze onset](https://pmc.ncbi.nlm.nih.gov/articles/PMC4369292/).
  The steering threshold is a rig choice. A shot uses the standing or kneeling reach immediately.
- **Prone turn.** [`Posture.Pivot`](../Assets/Scripts/Simulation/Posture.cs) compares
  two ways to reach a new bearing. In the prone pose of actor 3 at tick 436 of the
  attack (`wr.a1`, `prone_drop-0`), horizontal hip-to-shoulder and hip-to-elbow
  distances were r = 0.48149 m and e = 0.74910 m. Upper arm length L = 0.29988 m,
  minimum shoulder height above the elbow h = 0.08343 m. Holding hips and elbow fixed,
  the cosine rule gives a full sweep S = 2 acos((r² + e² + h² − L²)/(2re)) = 20.36°.
  This assumes the full sector is available. Scaling all lengths equally cancels out.
- **Time to replant.** In the four forward crawls in [Takes.bytes](../Assets/Resources/Field/Takes.bytes)
  (blob `6d41e7c48`), project elbow relative to shoulder onto travel. Count complete forward
  excursions between extrema of at least half an upper arm (0.1575 m). The 24 reaches took
  a median 12.5 frames at 30 Hz, or 0.417 s (middle half 0.358–0.608 s).
  Using that for a sideways move is an estimate. No usable sideways take measured it.
- **Choice and clock.** For angle θ beyond S, compare θ/5 + (ceil(θ/S) − 1) × 20 × 12.5/30
  ticks prone with 26 + (2 + θ/11) + 20 ticks via a knee. Divide both by
  `PersonalPace × member speed / rifleman speed`. Role speed as a load proxy is **set by eye**.
  Count only whole ticks saved. Under fire the saving must exceed that man's reaction ticks.
  Round the chosen total once. At unit pace 90° costs 51 ticks flat versus 56 via a knee.
  Just above 5S (101.8°) the fifth replant makes the knee quicker. At 150° the knee takes
  62 ticks. This predicts the faster route, not a measured human preference.
- **Evidence for the switch.** [Brown et al., 2017](https://doi.org/10.1177/1541931213601982)
  used a fixed 50° separation to elicit whole-body repositioning. [Choi et al., p. 344](https://doi.org/10.1007/978-3-319-41694-6_35)
  excluded prone trials at separations of 50° or more. Neither measured when people choose
  to kneel. [FM 3-22.68, §4-58](https://www.benning.army.mil/infantry/doctrinesupplement/atp3-21.8/PDFs/fm3_22x68.pdf#page=163)
  describes large turns supported on elbows and toes.
- **How to estimate the angle.** Adapt the method [Solis-Escalante et al., fig. 2](https://doi.org/10.1111/ejn.14972)
  used for reactive stepping. For turns from rest with a free choice of posture, record the
  absolute change in bearing θ in degrees and whether the person rose to a knee. Count
  repeated low pivots as staying prone. Fit `log(P(knee) / (1 − P(knee))) = a + bθ`.
  The equal-choice angle is `−a/b` if the probability rises through 50% within the observed
  range. This estimates preference. We lack prone trials with a free choice of posture.
- **Over 20%, different tasks.** [USARIEM T03-15, June 2003, p. 9 and table 40][marine] timed Marines
  walking at about 3 mph who “dropped to a prone position on a mat and shouldered the weapon”.
  Fighting-load means were 2.252–2.425 s. [USARIEM T03-16, July 2003, tables 2 and 69][scorpion]
  reports 2.58–2.65 s with 27.26–28.89 kg. Together these are 88–121% longer than 1.20 s.
- **Prone to first running footfall.** [Peoples et al., 2010, pp. 10, 28 and 33][peoples] filmed
  Australian infantrymen from the first upward hip movement to the first running footfall. 31 took part and
  17 finished this test. [Thompson, 2019, p. 24, table 4][thompson] read means of 1.04 s at 4.70 kg and 1.53 s
  at 29.23 kg off fig. 3.8. The game's 1.80 s includes settling the rifle, which the study did not time.
- **Walk to first aimed shot.** Headless game at `084b318b4`, seed 0, open level ground, target
  appearing 60 m ahead. Each squad slot received the prone order in its own run, with and
  without a halt, at two points in the walk (six slots × four armies × two orders × two points).
  With 0.36–0.40 m left, all 42 rifle trials fired at 1.25–1.35 s (median 1.25 s).
  The rifle was ready on ticks 10–13, before the posture settled on tick 25. Giving the order
  earlier in the walk gave a median 2.65 s with a halt and 2.90 s without. Remaining movement
  delayed fire. These times use actual launches. The Marine trials ended at the shoulder.

### Free recoil

The picture only. `Kick` in `SoldierHands.cs` gives the weapon a speed `V = (m + 1.75c)·v/M` at each launch, with bullet `m`,
powder `c`, muzzle speed `v` and empty weapon `M` ([SAAMI, 2018][recoil], gas factor 1.75 for high-powered rifles).
Powder follows from the bullet's energy at 1.2 kJ per gram. The published loads give 1.07 (M855: 62 gr bullet, 26.1 gr powder,
3,025 ft/s) and 1.16 (M80: 146 gr, 46 gr, 2,750 ft/s, both 78 ft from the muzzle, [TM 43-0001-27, pp. 10-19 and 11-17][loads])
and about 1.3 ([M43: 7.97 g, 1.50–1.70 g][m43]). Ten percent more or less powder changes `V` by about 3%.

| Weapon | Bullet g · speed m/s · weapon kg | V, m/s |
| --- | --- | --- |
| M7, suppressed | [7.32][fury] · [915 · 4.46][m7] | 2.42 |
| M250, suppressed | 7.32 · 915, the M7's speed **by eye** · [6.6][m250] | 1.63 |
| M240B | [9.46][loads] · [853 · 12.5][m240] | 0.99 |
| M110 | [11.34 · 783 · 6.27][m110] | 2.05 |
| HK416 | [4.02][loads] · [790 · 3.12][hk416] | 1.48 |
| AK-12 | [3.43][r545] · [890 · 3.7][ak12] | 1.30 |
| RPK-74M | 3.43 · [960][rpkv] · [4.7][rpk] | 1.17 |
| PKP · PKM | 9.6 · [825][pk], the PKM's speed for both · [8.7][pkp] · [7.5][pk] | 1.36 · 1.58 |
| SVD | [9.8][r54] · [830 · 4.3][svd] | 2.84 |
| AS Val · VSS | [16.1 · 290][r9] · [2.5 · 3.4][val] | 1.98 · 1.46 |
| QBZ-191 · QJB-201 | [4.6 · 915][r58] · [3.1][qbz] · [5][qjb] | 2.19 · 1.36 |
| QJY-201 | 9.46 · 853, the M80's · [8][qjy] | 1.54 |
| QBU-191 | [5 · 870][r58] · 4 **by eye** | 1.69 |
| QCW-05 | 5 **by eye** · [150 · 2.2][qcw] | 0.35 |
| AKM · AKMS | [7.9][r762] · [715 · 3.3 · 3.5][akm] | 2.35 · 2.22 |
| RPK | [7.9][r762] · [745 · 4.8][rpk762] | 1.72 |
| RPD | 7.9 · [735 · 7.4][rpd] | 1.09 |
| Zastava M76 | [12.8][r792] · [730 · 4.6][m76] | 2.82 |

The 5.8 mm speeds come from the longer barrel of the QBZ-95. Magazine, belt and sights are left out, so a full weapon kicks 10–25% less. What a muzzle brake or suppressor takes off is left out too.
A launcher gives 0.4 m/s **by eye**: its blast leaves at the back. The shoulder answers as a spring of 1500 s⁻² with damping 44 s⁻¹,
**by eye**. The AKM then moves back 3.1 cm and the M240B 1.3 cm. Nine shooters on their feet with a .308 rifle let it travel
[10.0 ± 3.1 cm][shoulder] in single shots, so the spring is on the stiff side. It has to be ready again after 1.5 ticks in a burst.

### When a man reacts

Row 5 in the picture. Each man keeps his own delay inside an even band whose deviation is the measured one.

- A shot within earshot: distance ÷ 343 m/s, then 236 ± 57 ms until his head turns (`Hear`).
- A grenade coming down: 275 ± 37 ms after he can see it (`Shy`). Its last 0.15 s of flight counts as seen, **by eye**.
- A burst nearby: the blast moves him at once. His neck pulls the head in 60 ms later (`Jolt`).
- A burst within earshot turns heads like a shot, by the same delay, if this side sees it (`Startle`, `HearReport`).

### Conversation

`SoldierHands.Regards` uses a look of duration `t` followed by a pause of `t × (1 − p) / p`.
[Argyle and Ingham, reported by Cummins, pp. 6–7](https://cspeech.ucd.ie/Fred/docs/cumminsBlinkingGazeSub2Revised.pdf#page=6)
give gaze shares `p` of 41% while speaking and 75% while listening. A speaker tends to look away as a turn begins.
[Binetti et al. (2016)](https://doi.org/10.1098/rsos.160086) measured a mean preferred mutual gaze of 3.3 s.
Using this for a stationary soldier, the 2–4.6 s spread, shortening the first pause and a 1 s glance on the march
are animation estimates **by eye**. Short lines and interruptions change the actual shares.

### Hands over a wall

`Crest` supplies the visible half-width and top of the board or bags. On the open Line glove the heel is
33 mm below the wrist, the pads 5 mm above it and the reach 164 mm. `Press` therefore pitches the palm
by atan(38/164). `Move` lifts the wrist before the fingers reach the near edge. `ClearCrest` tests the butt,
magazine and muzzle with the weapon's `KitRadius`. Spreading the thumb a quarter turn and lifting on a
one-to-one slope outside the lip are animation choices **by eye**. Checked against the skinned vertices
of Line and Guard at 60 frames per second on Foundry, six bag and four rail crossings.

### Pace of work

Strokes run in real time, the job itself on the work clock. These compare the takes with measured work.

- **Digging.** A spade stroke takes 2.7–3.7 s, 16–22 a minute. [CCOHS][shovel] gives 18–21 scoops a minute as the most efficient rate
  and advises about 15 for long work.
- **Hammering.** A blow each 0.9–1.1 s. [Buchanan et al., 2016][hammer] studied one strike a second.
- **Sandbags.** 4.75 s from pile to wall, **by eye**. No timing of a single bag was found.
- **Dragging.** The pull on the fists, 430 N back and 230 N down for a 110 kg load, is **by eye**. Studies of casualty drags report
  muscle activity and speed, no newtons.
- **Rope.** Landing at 2.1 m/s and cushioning over 0.33 m are **by eye**.

[similarity]: https://doi.org/10.1111/j.1469-7998.1983.tb04266.x
[transition]: https://doi.org/10.1242/jeb.200.4.821
[walk]: https://spot.colorado.edu/~kram/dynsimwalk.pdf#page=5
[run]: https://pubmed.ncbi.nlm.nih.gov/31268993/
[ruck]: https://pubmed.ncbi.nlm.nih.gov/26327552/
[peoples]: https://ndownloader.figshare.com/files/50443614#page=21
[thompson]: https://upload.wikimedia.org/wikipedia/commons/5/5e/PAYING_FOR_WEIGHT_IN_BLOOD-_AN_ANALYSIS_OF_WEIGHT_AND_PROTECTION_LEVEL_OF_A_COMBAT_LOAD_DURING_TACTICAL_OPERATIONS_%28IA_payingforweighti1094562831%29.pdf#page=49
[loaded-run]: https://doi.org/10.1016/j.jbiomech.2016.10.043
[vest]: https://ortho.stanford.edu/content/dam/sm/ortho/documents/humanperformance/publications/Silder_JOB_2015.pdf#page=3
[sprint]: https://journals.biologists.com/jeb/article-pdf/208/14/2809/1252651/2809.pdf#page=2
[curve]: https://doi.org/10.7717/peerj.8222
[recoil]: https://saami.org/wp-content/uploads/2025/03/Gun-Recoil-Formulae-2018-07-9.pdf
[loads]: https://bulletpicker.com/pdf/TM-43-0001-27.pdf
[m43]: https://www.yugoimport.com/sites/default/files/documents/2023-12/7.62%20x%2039%20mm%2C%20BALL%2C%20M43%20Belom.pdf
[shoulder]: https://open.uct.ac.za/bitstreams/4505ca73-91fc-4f1f-bf2e-03455898d539/download
[shovel]: https://www.ccohs.ca/oshanswers/ergonomics/shovel.html
[hammer]: https://ergo.wisc.edu/wp-content/uploads/sites/901/2020/11/Buchanan-et-al-2016.pdf
[fury]: https://en.wikipedia.org/wiki/.277_Fury
[m7]: https://en.wikipedia.org/wiki/M7_rifle
[m250]: https://en.wikipedia.org/wiki/M250_light_machine_gun
[m240]: https://en.wikipedia.org/wiki/M240_machine_gun
[m110]: https://en.wikipedia.org/wiki/M110_Semi-Automatic_Sniper_System
[hk416]: https://en.wikipedia.org/wiki/Heckler_%26_Koch_HK416
[ak12]: https://en.wikipedia.org/wiki/AK-12
[rpk]: https://modernfirearms.net/en/machineguns/russia-machineguns/rpk-74-eng/
[rpkv]: https://weaponsystems.net/system/1376-Kalashnikov%20RPK-74
[pk]: https://en.wikipedia.org/wiki/PK_machine_gun
[pkp]: https://en.wikipedia.org/wiki/PKP_Pecheneg_machine_gun
[svd]: https://en.wikipedia.org/wiki/SVD_(rifle)
[val]: https://en.wikipedia.org/wiki/AS_Val_and_VSS_Vintorez
[qbz]: https://en.wikipedia.org/wiki/QBZ-191
[qjb]: https://modernfirearms.net/en/machineguns/china-machineguns/qjb-201-qjs-161-2/
[qjy]: https://en.wikipedia.org/wiki/QJY-201
[qcw]: https://en.wikipedia.org/wiki/QCW-05
[akm]: https://en.wikipedia.org/wiki/AKM
[rpk762]: https://www.bicc.de/Publikationen/SALW_Guide_2021_Edition.pdf#page=135
[rpd]: https://en.wikipedia.org/wiki/RPD_machine_gun
[m76]: https://en.wikipedia.org/wiki/Zastava_M76
[r545]: https://en.wikipedia.org/wiki/5.45%C3%9739mm
[r762]: https://en.wikipedia.org/wiki/7.62%C3%9739mm
[r54]: https://en.wikipedia.org/wiki/7.62%C3%9754mmR
[r792]: https://en.wikipedia.org/wiki/7.92%C3%9757mm_Mauser
[r9]: https://en.wikipedia.org/wiki/9%C3%9739mm
[r58]: https://en.wikipedia.org/wiki/5.8%C3%9742mm
[breath]: https://www.frontiersin.org/journals/physiology/articles/10.3389/fphys.2017.00922/full
[orient]: https://www.mbfys.ru.nl/staff/goossens/Papers/expbrainres_1997.pdf#page=9
[startle]: https://pmc.ncbi.nlm.nih.gov/articles/PMC2277050
[turn]: https://doi.org/10.3390/s21082827
[marine]: https://web.archive.org/web/20170430043149id_/http://www.dtic.mil/dtic/tr/fulltext/u2/a416176.pdf#page=56
[scorpion]: https://www.researchgate.net/publication/235088494

## Automatic field resolution

[FieldScale](../Assets/Scripts/View/FieldScale.cs) targets 60 frames per second.
The budget B is 1,000/60 ms. Only focused, unpaused play counts. Discard the first
four completed readings after a break or resize and after changing scale. A missing
timing casts no vote. Exclude stalls longer than 6B on either clock.

Every fifth of a second, with at least three readings, take the medians of GPU time G,
frame interval F and CPU time C. For C use the larger of main time less
[present wait](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityengine/frametiming/cpumainthreadpresentwaittime)
and [render thread time before Present](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityengine/frametiming/cpurenderthreadframetime).
Neither clock alone tells what a picture costs the chip. G also counts the wait for the picture
before it or for the screen, F also counts the CPU and the screen's beat. The work T is at most min(G,F).
An interval votes for fewer pixels only when T exceeds B, G is no more than 2% below F and no more
than 2% above 2F, and C is below B. Two pictures at most are on the chip together, so a chip that is
busy without a break reads up to 2F: play log a187f928 shows F = 33 ms, G = 61 ms, the main thread
8 ms at work and 26 ms waiting. A longer G was a wait for something else. Where F is B to half a
hundredth and G exceeds it, sixty a second are held and nothing votes. Require three votes in the
last five intervals, including a fresh slow interval at the current scale.

With linear scale s and p the pixels' share of a full-sharpness picture, a picture costs
T(s) = T(1) (1 − p + p s²). The same picture just before and after a change of scale, r = T₂/T₁, gives
p = (1 − r)/((1 − s₂²) − r (1 − s₁²)). p starts at 1, the dearest guess for a step up, and moves half
way to each measurement (0.3 to 1). Drop ten percentage points, or twenty if the first step would
leave under 20% spare. If a reduction buys no time within 2% for two seconds, restore the sharper
picture and stop trying that reduction, once a minute at most.

One step up is predicted before it is tried. A second in which T at the next step stays within 90% of B
counts for it, a second in which it doesn't counts four against. Sixty such seconds raise the
scale, or forty while the view zooms, where the change isn't seen. They add up over every height
the player looks from. Before, each zoom by half started the minute anew, and in that log 60% stayed for
the rest of the battle. A step that has to be taken back within a minute stays closed until the height or number of
people changes by a factor greater than 1.5, or the measured cost falls by that
factor. Keep measurements by window dimensions for the battle.
Save only the sharpest scale held for a minute for the next battle. The thresholds
are presentation choices, checked in `FieldChecks.Sharpness` against synthetic
loads and the reported Mac stalls. The controller estimates the cause of a slow
frame. It cannot identify which application occupied the GPU.

## Reading the interface

[ISO 9241-303:2011, §5.5.4](https://previewnorm.com/iso/ISO%209241-303-2011%20PDF.pdf#page=19)
gives a 16 arc minute minimum for Latin capital height and recommends 20–22 for most tasks.
Holdfast uses 16 for ordinary text and 20 for orders, warnings and radio captions. We assume
a viewing distance of 500 mm for a laptop display up to 18 inches and 600 mm for larger displays.
Those distances and the cut between them are game choices.

For an angle of `a` arc minutes and distance `d` in mm, the capital height in render pixels is
`2 × d × tan(a × π / 21600) × pixelsPerInch / 25.4`. Both weights of IBM Plex Sans draw a
34-pixel capital at size 48. Multiply by 48/34 and round up once, then apply the player's battle
interface scale. Measurement, wrapping and drawing use this same minimum. Fullscreen uses the
ratio of rendered to display height. If display information is missing, the game uses the
system DPI or assumes 96 pixels per inch at 600 mm. The assumed distance cannot measure posture.

| Reference display | Minimum font size in render pixels | Orders, warnings, captions |
| --- | ---: | ---: |
| 1366 × 768 at 15.6 inches | 13 | 17 |
| 1512 × 982 at 14.2 inches | 17 | 21 |
| 3024 × 1964 at 14.2 inches | 33 | 42 |
| 1920 × 1080 at 24 inches | 15 | 18 |

The minimum layout scale is the larger of the ordinary reading size divided by 17 and the order
size divided by 21. At 3024 × 1964 that gives 2.0, preserving the layout of the 1512 × 982 view.
The player's size setting multiplies the battle scale. The window must still fit the 1170 × 676
canvas. When space runs out, the reading floors stop at 17 and 21 layout units, or 17 and 21
render pixels below that canvas size. Small windows can therefore fall short of the target angles.

### Time to read

[EBU subtitle check 12](https://qc.ebu.io/references/12/) cites BBC guidance of 160–180
words per minute. Holdfast uses the slower end and adds one second to notice a message.
For transient text the minimum is `max(player setting, 1 + words × 60 / 160)` in real
seconds, including a displayed speaker or unit name. A caption stays for the spoken
line if it lasts longer. New speech replaces old captions. Hover hints stay with their
control. Live threats remain while reported. A failed order gets one notice per reply,
even when its reason stays on the card. The extra second and 0.2 second fade are game
choices. Neither changes the simulation's reporting or damage grouping intervals.

### Crowded signs and warnings

[FAA guidance on multiple alerts](https://hfcc.dot.gov/publications/docs/GeneralGuidance/zz_FAA_GeneralGuidanceDoc_Chapter_04_Section_02.html)
puts the most urgent first. The tiers, weights and size curve below are game choices,
tuned by eye. Selected units keep full signs in screen order so their names stay clear.
Endangered units precede quiet units, then remembered contacts. A unit under fire or
incoming shells keeps a full sign. Incoming warnings precede damage and danger,
then other news. The alert list and Visit report keep the same order until the set changes.

Within a tier, use `S = danger × confidence / (1 + r²)`. Danger is one plus the radio
warning rank (`CommandPost.Severity`) divided by one plus the headquarters loss rank. This gives quiet units a
positive weight. Distance `r` is measured from the pointer in half-screen diagonals.
Confidence is 1 for current positions and the sight rule's probability of finding a
remembered contact inside the marker radius. Only reports with a location can be visited.

A collision can favour a smaller shape when it saves a move. Its preferred width is
`18 + (full width − 18) × S / (S + span in metres / 150)` in interface units. Choose
among the available shapes, keeping the current centre where possible. A clear sign
keeps its size and lettering. This changes neither sight nor report expiry.

### One alarm for one fight

Units within 150 m of each other are in one fight (`CommandPost.FightReach`), the reach at which the
radio already took two reports for the same news. A fight ends after 30 s without a report of fire
(`FightQuiet`). Its alarm sounds at the first report and again when the news is of a worse rank than
before (`CommandPost.Severity`), when the casualties have doubled since the last alarm, or when
another vehicle or squad is lost. Doubling keeps the number of alarms at `1 + log₂(casualties)`. The
alert list shows one row per fight, headed by its worst news. A pinned squad keeps its own row. The rules never read any of this.

Fire alone gets one "Under fire" row, when a fight begins, for the time it takes to read. It goes at once when
worse news arrives, and a newer fight takes its place. After that the gold edge and the arrows on a unit's sign, on the field and on
the map, show who is under fire. Visit report still reaches every unit under fire.

Over twelve computer battles in Town Control, 15 minutes each on both maps, one side's alarms
went from 49 to 13 per ten minutes. With the 15 s hush after each of them 25 of the old ones and 10 of
the new ones would sound. Both runs ended every battle in the same state.

A lost or stopped vehicle, a lost squad, site or town stays marked until its place has been in the
middle half of the picture for the time it takes to read its label, or was visited, or was put right.
Its row in the alert list only uses up reading time while it is on screen. The line to the shooter
stays 3 s and the ring that comes with a tone .6 s, both by eye.

### Back at a town after looking elsewhere

[St. John, Smallman and Manes, 2005](https://www.interruptions.net/literature/St_John-HFES05b.pdf) had 35
people watch a busy air picture with interruptions of 30 and 120 s. With a list of the changes, each linked to its place, they
answered 57 % faster than with the current picture alone and missed none. A replay at 20 times speed was worse than no help.
So Holdfast lists the changes and links each one, and has no replay.
A town counts as watched while the picture reaches its search radius: the distance from the middle of the picture to
the town is at most `75 m + span / 2`, and no map, menu or supply flight covers the field. After 30 real seconds without
that (`CatchUp.Away`), its label lists up to three changes when he returns. They come from the desk's own reports within
150 m of the town (`CommandPost.FightReach`) and from the public flags, worst first by `CommandPost.Severity`, then latest
first. A flag that changed hands ranks as a lost town whoever won it. Each unit has one line, with its worst news. What has been put right
since is left out.

The list stays for the sum of its lines' reading times and a line goes once it is visited. If he leaves before that, it waits
for his next return. A town must be in the picture for 1 s to count as seen, the same second it takes to notice a message.
While he watches, nothing is listed. The 30 s, the second and the three lines are game choices. The rules never read any of this.
Check: `RadioChecks.Missed`.

### When a town changes the lead

Points are public: each side's score and what its towns bring a second. With the town in hand the lead
comes after `⌊gap / gain⌋ + 1` seconds, for the slowest of the rivals ahead. It lasts `⌈lead / loss⌉`
seconds against the quickest of those behind. No time is given when a rival reaches the goal or
passes first (`FieldHud.Swing`). `TownChecks.Swing` compares 4,000 drawn scores with counting second by second.

### What the target signs mean

The signs are a guide to the kit, not a forecast of a shot. Recruit uses the issue and the field uses
the latest report. A full sign means one suitable weapon carries enough for one fresh target if its
shots hit. A small sign means some damage, or penetration only from another angle. The comparison
is rounds × damage per hit against the target's strength (`FieldHud.Targets`). Each portable launcher
counts separately. Vehicle crews report one total for paired rails.

The common references are one exposed soldier, a tank's front plate and an attack helicopter
(`Shot.HullDamage`, `Profile.Durability`), and one building's integrity (`BlastCharge.Breach`) or
a door the team can breach with its charge. Indirect fire uses the expected hull damage at the blast
centre (`VehicleBlastChance`). Only weapons posted to guard the sky (`GuardsAirspace`) and air missiles
count for aircraft. Other guns can still fire at a low helicopter. These comparisons are display
choices and leave aiming, range, damage and ammunition unchanged.

### Signs on any ground

[WCAG 2.2](https://www.w3.org/TR/WCAG22/#dfn-contrast-ratio) gives the contrast of two surfaces as
`(L₁ + .05) / (L₂ + .05)`. In the look back from the report a sign is a dark plate, L .011, with a rim in
its side's colour. The rim stands out from its own plate on every ground. Against the ground itself, the
rim or the plate always reaches at least the root of that contrast.

| Rim | On its plate | On the poorest ground |
| --- | ---: | ---: |
| Ours, L .686 | 12.1 : 1 | 3.5 : 1 |
| Enemy, L .419 | 7.7 : 1 | 2.8 : 1 |

WCAG asks [3 : 1](https://www.w3.org/TR/WCAG22/#non-text-contrast) of graphics.

### City river and road bridges

- `RiverSurvey` reads bank rings, dry islands, deck centrelines and support distances in world metres. The two Old Bridge roadways stay separate. The water datum is shared by all pieces of this reach. The flat water level, bed depth, pier spacing, truss members and parapet dimensions are model assumptions, not soundings or a structural survey. `Battlefield.RiverCrossings` rasterizes the rings on the existing metre grid. The bank continues its assumed 1 in 3 grade below water to the survey depth. Within the top metre of submerged bank, deterministic patches of silt up to 0.5 m deep taper to zero with depth. Both traversal and transparency sample this bed. The approach is cut for the slab, feathered over the diagonal of a metre cell. The bank uses the same seven-spray bulrush and transmitted sunlight as the field vegetation (`Art/valley.py`, `Grove.shader`). One clump fits a half-metre square, based on the 46 cm spray width. Reed stands occupy about 70% of 12 m cells. Within them the roots follow a band centred 10 cm below water with a half-width varying from 15 to 30 cm in 3 m patches, leaving exposed mud above. Height variation, clumping, shelf grade and silt relief are art assumptions. Infantry following a dry bank can pass underneath when headroom below the slab clears standing eye height plus the crown. The shallow margin stops where the water would cover the game's prone silhouette (`ShotPath.ProneHeight`), a gameplay proxy shared by the two route grids.
- `BridgeSpan.Build` supplies the same steel and concrete faces to the picture, sight and projectile tests. Existing span integrity, charges, repair and gravity apply. `FieldEffects.Splash` uses the impact's existing visual scale as a rise in metres, with vertical velocity √(2gh). Foam tint and the use of the existing pressure hiss for spray are by ear and eye.
- `River.shader` uses Beer–Lambert opacity 1 − exp(−k × depth / cos θ) with water index 1.333 and the refracted view angle. k = 2.49 m⁻¹ is the low end of the measured turbid-water range in [USGS WRI 97-4064, table 2](https://pubs.water.usgs.gov/wri974064/pdf/wri97-4064.pdf), a visual proxy, not a local measurement. The wind-driven mean square slope is 0.003 + 0.00512 × wind speed in m/s ([Cox and Munk, via NASA SeaWiFS](https://ntrs.nasa.gov/api/citations/19950025799/downloads/19950025799.pdf#page=52)). This open-water model is approximate in a sheltered river. `FieldView.RiverCurrent` follows the greatest mutual overlap of surveyed outer-bank intervals on adjacent rows. Islands split the surface without changing the underlying reach. The tangent shared at a fork blends into the branch’s own tangent over half its opening width, a geometric approximation. Fit the southbound tangent by least squares to each reach’s midpoints over its mean width, weighted by width and a triangular window. Fitting all the channels together pulled the main current towards a distant western bend. Using the local width alone reversed the tangent at a narrow tip on row 1682. The 1 m/s full-depth speed, square-root fade into the shallows, noise scales and silt colour are art settings. Reflection uses the field sky and main light. Verification must include the river in the shader warm-up trace.
- Smooth cubic interpolation of independent uniform samples gives component variance (26/35)²/12 in two dimensions, from integrating the squared weights. Noise on a lattice makes waves two to four times as long as its spacing. Over 250 to 400 m of water a breeze of 1.3 to 5 m/s raises waves 0.3 to 0.7 m long by the JONSWAP fetch law, and they hold about a third of the slope variance. So the 0.2 m lattice takes 35%. The 1 m lattice keeps 2% for the current's own boils, by eye, and none is coarser: 24% on 4 m stood on the water as dark tufts 3 to 8 m wide from 200 m up, and 39% on 1 m tore the noon glare into white rags 1 to 3 m wide. A lattice is drawn until its shortest wave, two steps long, has two pixels left (the Nyquist limit), fading from four pixels on. The pixel is measured by its area on the water. Fading at twice that length by the pixel's longer side hid waves the picture could still show, and the morning glare beside Old Bridge became one blank white sheet, brightness 240 of 255 with a spread of 0.7. Wind patches travel with the field wind and modulate its speed around the mean. The remaining 63% and any variance finer than the projected pixel footprint feed the sun reflection. The angular width of a glint scales with the RMS facet slope, √0.63 = 0.79 of the full wave slope. For direct sunlight, filter at that fraction of each wavelength. Keep the full wavelength for sky reflection and shading. These scales and fractions are visual approximations. The [sun glitter reflectance](https://ntrs.nasa.gov/api/citations/19830024910/downloads/19830024910.pdf#page=125) uses the half-vector Fresnel factor. The field measures sunlight relative to a diffuse white surface, so π cancels the Gaussian slope density’s 1/π. Average radiance over unresolved slopes. Add 5.3 × 10⁻⁶ rad² for the squared facet tilt spanning the [Sun’s apparent radius](https://spacemath.gsfc.nasa.gov/SED12/VenusMath.pdf#page=6), (0.53°/4)² in radians. Closed pools entirely inside the survey approximate sheltered still water, with only this disc width and no through-current. For beam colour B after exposure and shadow, and water colour C including sky, add B I/(1 + k M) with k = max(1, max channels B/(1−C)). I is the glint on the resolved slope, filtered by the remaining variance. M uses the same slope distribution with its full variance about the wake normal. This exposes for the mean and preserves the ratio between bright crests and dark troughs. Using I instead of M in the denominator flattened the 08:39 reflection to a spread of 2.5 sRGB levels. When the waves are smaller than a pixel or the pool is still, I = M. Suspended sediment receives light through the level surface even as ripples tilt the reflection. The [CIE type 12 clear sky, table A1](https://scholars.cityu.edu.hk/files/28907260/Lou_2016_IOP_Conf._Ser._Earth_Environ._Sci._40_012018.pdf#page=11) redistributes the field’s sky light by direction. Its cosine-weighted hemispherical mean divided by π is approximated by 0.60 + h(0.47 − 0.11h), h the sine of sun altitude, from 80 × 120 midpoint samples at each tenth of h. For overcast the normalized distribution is 3(1 + 2 sin elevation)/7. Wind lanes use 60 × 7 m patches. The river mesh integrates the fitted eastward slope dx/dz by trapezoids along northing z. Subtracting that offset from x keeps 6 × 60 m streaks on the same path through bends. Two fields crossfade over 24 s. The 60 m bends, 12 m lateral wander, cloud scale and extra suspended silt fading over the first metre of depth are visual estimates. Both colour and slope turn with the wake at each pier. Each row shares its vertices with both neighbouring strips. Only stretches of constant bed depth beyond the reed band collapse, since velocity is constant there along a row. A repeating 256² RG8 lattice supplies two independent samples at the same cubic weights as the procedural noise. The 1 m and 0.2 m bands repeat individually at 256 and 51.2 m before current and wind distortion. The lattice size is a texture budget, not a physical scale. Span shadows share the eight corners of each box across its six faces, preserving the lattice openings.
- The [July 2026 view along both bridges](https://ashourland.net/2026/07/09/محافظة-الأنبار-تفتتح-الممر-الثاني-لج/) gives median sRGB (152, 175, 157) and (150, 173, 153) in open water on either side. FF39 at 300 m gave (112, 115, 91) and (110, 113, 90). FF46 gave (124, 143, 132) and (123, 143, 132), with only about two sRGB levels of standard deviation per channel. The 300 m first-look capture showed yellow and blue patches. Silt mixes broad pools and narrow streaks that travel with the current. The photograph is taken at a flat angle and holds a good share of reflected sky, so its colour is no reflectance of the water itself. The two greens reflect 8 to 13 %, about what turbid rivers send back. They were 16 to 27 % before, as bright as dry grass, and no sky showed on them. They span 0.035 in linear red. Sky reflection stays separate. The mesh follows the outer height survey beyond the playable edge, continuing the last surveyed current. The endpoints are art estimates for the brown-green cast of suspended sediment. This is a reference for daylight colour, not a measurement of sediment concentration.
- `FieldView.RiverRows` records the span at each metre of each course. The water projects the reflected view and sun rays onto the slab. Truss coverage at half height is an approximation. The piers shed alternating wakes at f = 0.2 U/D for current U and pier width D, using the [long cylinder Strouhal approximation](https://ntrs.nasa.gov/api/citations/20100024482/downloads/20100024482.pdf#page=6) for rectangular supports. Spread, decay, colour and the strength of cloud contrast are visual choices. Compare with the [USACE Fallujah barrage photograph](https://commons.wikimedia.org/wiki/File:Fallujah_Barrage_USACE_NWD.jpg) for water and the [2008 USMC photograph](https://www.dvidshub.net/image/79779/war-torn-city-raises-ashes) for the green steel. That historic photo shows one two-way truss. [West](https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/18/105287/162935) and [east](https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/18/105287/162936) aerial imagery shows a second alignment, incomplete in that image. The [July 2026 reopening photograph](https://shafaq.com/ar/مجتـمع/ال-نبار-عادة-افتتاح-جسر-الفلوجة-الحديدي) confirms both trusses and the blue-green enamel. The colour multiplier is an art approximation against the olive swatch. Each driving face uses the same world-space street material and survey as its approaches. Only the slab underneath, its edges and the kerbs retain the concrete finish.
