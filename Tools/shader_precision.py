"""Check compiled field coordinates on the build machine.

python3 Tools/shader_precision.py Library/AlderBuild/Library/ShaderCache/shader --since <build-start-file>
python3 Tools/shader_precision.py path/to/disassembly  # .metal or .spvasm (DXC -Fc)

Use the build start time to exclude cached variants of earlier player versions.
Reflection cube directions are unit vectors, not positions.
"""
import argparse
from collections import Counter
from pathlib import Path
import re


def coordinates(text):
    """The sampler comes first. Stop before bias, array layer or comparison depth."""
    depth = 0
    for i, char in enumerate(text):
        if depth == 0 and char in ',)':
            return text[:i]
        depth += (char == '(') - (char == ')')
    return text


def metal(text, world):
    """Only the coordinate argument needs full precision.

    >>> list(metal('_Streets.sample(s, float2(u_xlat16_1.xy))', ()))
    ['_Streets']
    >>> list(metal('_Shadow.sample_compare(s, float2(x, y), u_xlat16_1.z)', ()))
    []
    >>> list(metal('floor(float2(u_xlat16_2.zw))', ()))
    ['floor input']
    """
    cubes = set(re.findall(r'\b(?:depth|texture)cube(?:_array)?<[^>]+>\s*(\w+)', text))
    for semantic in world:
        if re.search(r'\bhalf[234]?\s+' + semantic + r'\s*\[\[', text):
            yield 'world ' + semantic
    names = set(re.findall(r'\bhalf[234]?\s+(\w+)\s*(?:[;=]|\[\[)', text))
    def narrow(arg):
        return re.search(r'\b(?:u_xlat16_|half[234]?\s*\()', arg) or names.intersection(re.findall(r'\w+', arg))

    for read in re.finditer(r'\b(\w+)\.(?:sample|sample_compare|gather|gather_compare)\(\w+,\s*([^\n]+)', text):
        if read[1] not in cubes and narrow(coordinates(read[2])):
            yield read[1]
    for seed in re.finditer(r'\b(?:fract|floor|sin|cos)\(([^;\n]*)', text):
        if narrow(coordinates(seed[1])):
            yield seed[0].split('(')[0] + ' input'


def spirv(text):
    r"""A promotion at the sampler cannot recover a rounded input.

    >>> list(spirv('OpDecorate %uv RelaxedPrecision\n%v = OpFConvert %float2 %uv\n%c = OpImageSampleImplicitLod %color %image %v'))
    ['texture coordinate %v']
    """
    # Follow converted coordinates too. Casting a rounded UV back to float loses the same bits.
    narrow = set(re.findall(r'OpDecorate\s+(%\w+)\s+RelaxedPrecision', text))
    positions = set(re.findall(r'OpName\s+(%\w+)\s+"(?:\w+\.)?(?:world|positionWS|planeWS|seed)"', text, re.I))
    cubes = set()
    for line in text.splitlines():
        fields = line.split()
        if len(fields) < 4 or fields[1] != '=':
            continue
        result, _, op, typ, *args = fields
        if (op == 'OpTypeImage' and args[0] == 'Cube') or typ in cubes:
            cubes.add(result)
        if (op == 'OpTypeFloat' and typ == '16') or typ in narrow:
            narrow.add(result)
        if op in ('OpFConvert', 'OpCopyObject', 'OpCompositeExtract', 'OpLoad') and args[0] in narrow:
            narrow.add(result)
        if op == 'OpTypePointer' and args[0] in narrow:
            narrow.add(result)
        if result in positions and result in narrow:
            yield 'world or seed ' + result
        if op.startswith(('OpImageSample', 'OpImageDrefGather', 'OpImageGather')) and args[0] not in cubes:
            if args[1] in narrow:
                yield 'texture coordinate ' + args[1]
        if op == 'OpExtInst' and args[1] in ('Fract', 'Floor', 'Sin', 'Cos') and args[2] in narrow:
            yield args[1] + ' input ' + args[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('--since', type=Path)
    args = parser.parse_args()
    start = args.since.stat().st_mtime if args.since else 0
    field = Path(__file__).resolve().parents[1]/'Assets/Resources/Field'
    world = {p.stem: set(re.findall(r'\b(?:world|positionWS|planeWS|seed)\s*:\s*(TEXCOORD\d+)', p.read_text()))
             for p in field.glob('*.shader') if not p.name.startswith('.')}
    checked, failures = Counter(), Counter()
    for path in args.root.rglob('*'):
        if path.suffix not in ('.bin', '.metal', '.spvasm') or path.stat().st_mtime < start:
            continue
        name = path.stem
        if path.suffix == '.bin':
            name = path.parent.parent.name[:-4]
            if name not in world:
                continue
        if path.name.startswith('.'):
            continue
        data = path.read_bytes().decode('latin1')
        if path.suffix == '.spvasm':
            if 'OpEntryPoint' not in data:
                raise SystemExit(f'No SPIR-V entry point in {path}')
            issues = set(spirv(data))
        else:
            if 'fragment ' not in data or 'metal_stdlib' not in data:
                continue
            issues = set(metal(data, world.get(name, ())))
        checked[name] += 1
        if issues:
            failures[name] += 1
            print(path, ', '.join(sorted(issues)))
    print(f'{sum(checked.values())} programs, {sum(failures.values())} unsafe', dict(failures))
    if not checked:
        raise SystemExit('No compiled field programs found')
    return int(bool(failures))


if __name__ == '__main__':
    raise SystemExit(main())
