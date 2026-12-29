# Unit signs

Use the whole transparent square. The clear margin keeps related vehicles to scale.
Use `small` at 28–40 px for units and **at least 40 px for weapons**. Use `large`
at 160 px. Both cuts are supplied at four times their design resolution in white
on transparent, ready to tint. Any contrast shadow belongs to the interface.

Look up the model name, or `{model}_{mount}` for an individual weapon, in
[index.csv](index.csv). Each size column names the canonical PNG stem in that
folder. Pack each stem once per size. Both left and right names are present
even when their silhouettes match. A smoke bank uses the single suffix `_Smoke`.

The small cut separates overlapping bipod legs and enlarges feeds, cabin doors
and wing stores so the classes read at a glance. Coaxial and bow guns share
one receiver, barrel and belt box. Sealed tubes use the exposed Apache missile
as a symbol. Rockets show the tail fins alone to distinguish them from guided
missiles. The tank round uses the cartridge sculpt scaled to the ejected case.

Run the Blender command in [unit_signs.py](../unit_signs.py) against the current
model exports with `Art/UnitSigns` as the output directory. The role names are
asset keys. Use the game's short display names for captions.
