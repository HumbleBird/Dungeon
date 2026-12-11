# Headless Blender: key-pose clips for VARCO-rigged characters, exported as <Name>@<Clip>.fbx.
# usage: blender -b --python anim2.py -- <Characters dir> <out dir> <preview dir> <Name@Clip> [...]
# Rig axes: up +Z, forward -Y, character's left +X. Rotations are degrees about T-pose axes of the parent:
#   spine/head x+ = bend forward;  leg x- = swing forward, shin x+ = knee bend;
#   left arm  y+ = lower, z- = forward;  right arm y- = lower, z+ = forward.
import bpy, sys, math, os
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:]
cdir, odir, pdir, jobs = args[0], args[1], args[2], args[3:]
D = math.radians

STAND = {'LeftArm': (0, 72, -6), 'RightArm': (0, -72, 6), 'LeftForeArm': (0, 0, -10), 'RightForeArm': (0, 0, 10)}

def P(**bones):  # key pose = stand + overrides; 'Hips_loc' is in hip-heights
    d = dict(STAND); d.update(bones); return d

CLIPS = {
    # Lunge and bite: rear back, throw arms forward, bite with a head shake, recover.
    'Zombie@Infect': [
        (0, P(Spine=(12, 0, 0), Neck=(-8, 12, 0))),
        (14, P(Spine=(-12, 0, 0), Spine1=(-6, 0, 0), Head=(-20, 0, 0), LeftArm=(0, -15, -70), RightArm=(0, 15, 70),
               LeftUpLeg=(8, 0, 0), RightUpLeg=(-6, 0, 0), RightLeg=(14, 0, 0), Hips_loc=(0, 0.05, -0.02))),
        (24, P(Spine=(30, 0, 0), Spine1=(12, 0, 0), Neck=(10, 0, 0), Head=(22, 0, 0), LeftArm=(0, 8, -88), RightArm=(0, -8, 88),
               LeftForeArm=(0, 0, -35), RightForeArm=(0, 0, 35), LeftUpLeg=(-38, 0, 0), LeftLeg=(32, 0, 0), RightUpLeg=(22, 0, 0),
               Hips_loc=(0, -0.16, -0.07))),
        (29, P(Spine=(32, 0, 0), Spine1=(12, 0, 0), Neck=(10, 0, 0), Head=(26, 18, 0), LeftArm=(0, 10, -88), RightArm=(0, -10, 88),
               LeftForeArm=(0, 0, -45), RightForeArm=(0, 0, 45), LeftUpLeg=(-38, 0, 0), LeftLeg=(32, 0, 0), RightUpLeg=(22, 0, 0),
               Hips_loc=(0, -0.16, -0.07))),
        (34, P(Spine=(32, 0, 0), Spine1=(12, 0, 0), Neck=(10, 0, 0), Head=(26, -18, 0), LeftArm=(0, 10, -88), RightArm=(0, -10, 88),
               LeftForeArm=(0, 0, -45), RightForeArm=(0, 0, 45), LeftUpLeg=(-38, 0, 0), LeftLeg=(32, 0, 0), RightUpLeg=(22, 0, 0),
               Hips_loc=(0, -0.16, -0.07))),
        (39, P(Spine=(30, 0, 0), Head=(24, 10, 0), LeftArm=(0, 10, -85), RightArm=(0, -10, 85), LeftForeArm=(0, 0, -40),
               RightForeArm=(0, 0, 40), LeftUpLeg=(-34, 0, 0), LeftLeg=(30, 0, 0), RightUpLeg=(20, 0, 0), Hips_loc=(0, -0.14, -0.06))),
        (54, P(Spine=(12, 0, 0), Neck=(-8, 12, 0))),
    ],
    # Life drain: reach out with claws, arch back and pull the life toward the chest, trembling.
    'Ghoul_Matron@Drain': [
        (0, P()),
        (12, P(Spine=(-6, 0, 0), Head=(-10, 0, 0), LeftArm=(0, -5, -80), RightArm=(0, 5, 80), LeftHand=(0, -30, 0), RightHand=(0, 30, 0))),
        (20, P(Spine=(-14, 0, 0), Spine1=(-6, 0, 0), Head=(-24, 0, 0), LeftArm=(0, -12, -78), RightArm=(0, 12, 78),
               LeftHand=(0, -40, 0), RightHand=(0, 40, 0), Hips_loc=(0, 0.03, 0.02))),
        (28, P(Spine=(-16, 2, 0), Spine1=(-6, 0, 0), Head=(-28, 0, 4), LeftArm=(0, -8, -60), RightArm=(0, 10, 64), LeftForeArm=(0, 0, -45),
               RightForeArm=(0, 0, 42), LeftHand=(0, -40, 0), RightHand=(0, 40, 0), Hips_loc=(0, 0.04, 0.03))),
        (36, P(Spine=(-18, -2, 0), Spine1=(-8, 0, 0), Head=(-30, 0, -4), LeftArm=(0, -10, -50), RightArm=(0, 8, 50), LeftForeArm=(0, 0, -75),
               RightForeArm=(0, 0, 75), LeftHand=(0, -40, 0), RightHand=(0, 40, 0), Hips_loc=(0, 0.05, 0.03))),
        (44, P(Spine=(-20, 2, 0), Spine1=(-8, 0, 0), Head=(-34, 0, 4), LeftArm=(0, 0, -40), RightArm=(0, 0, 40), LeftForeArm=(0, 0, -100),
               RightForeArm=(0, 0, 100), LeftHand=(0, -30, 0), RightHand=(0, 30, 0), Hips_loc=(0, 0.05, 0.03))),
        (52, P(Spine=(10, 0, 0), Head=(14, 0, 0), LeftForeArm=(0, 0, -60), RightForeArm=(0, 0, 60), LeftArm=(0, 40, -40), RightArm=(0, -40, 40))),
        (62, P()),
    ],
    # Plague burst: hunch and gather, then throw chest and arms open with a roar.
    'Plague_Lord@Infect': [
        (0, P()),
        (16, P(Spine=(24, 0, 0), Spine1=(10, 0, 0), Head=(10, 0, 0), LeftArm=(0, 60, -30), RightArm=(0, -60, 30), LeftForeArm=(0, 0, -70),
               RightForeArm=(0, 0, 70), LeftUpLeg=(-20, 0, 0), RightUpLeg=(-20, 0, 0), LeftLeg=(36, 0, 0), RightLeg=(36, 0, 0),
               LeftFoot=(-16, 0, 0), RightFoot=(-16, 0, 0), Hips_loc=(0, 0.04, -0.045))),
        (24, P(Spine=(-18, 0, 0), Spine1=(-8, 0, 0), Neck=(-10, 0, 0), Head=(-26, 0, 0), LeftArm=(0, -25, 25), RightArm=(0, 25, -25),
               LeftForeArm=(0, 0, -15), RightForeArm=(0, 0, 15), LeftHand=(0, -20, 0), RightHand=(0, 20, 0), Hips_loc=(0, 0, 0.02))),
        (30, P(Spine=(-20, 3, 0), Spine1=(-8, 0, 0), Neck=(-10, 0, 0), Head=(-30, 4, 0), LeftArm=(0, -30, 22), RightArm=(0, 30, -22),
               LeftForeArm=(0, 0, -20), RightForeArm=(0, 0, 20), LeftHand=(0, -25, 0), RightHand=(0, 25, 0), Hips_loc=(0, 0, 0.02))),
        (36, P(Spine=(-20, -3, 0), Spine1=(-8, 0, 0), Neck=(-10, 0, 0), Head=(-30, -4, 0), LeftArm=(0, -28, 25), RightArm=(0, 28, -25),
               LeftForeArm=(0, 0, -15), RightForeArm=(0, 0, 15), LeftHand=(0, -25, 0), RightHand=(0, 25, 0), Hips_loc=(0, 0, 0.02))),
        (42, P(Spine=(-16, 0, 0), Head=(-22, 0, 0), LeftArm=(0, -20, 20), RightArm=(0, 20, -20), Hips_loc=(0, 0, 0.01))),
        (58, P()),
    ],
    # Holy smite: raise the sword to the sky, then drive it down into the ground on one knee-bend.
    'Paladin@Holy': [
        (0, P()),
        (16, P(Spine=(-10, 0, 0), Head=(-28, 0, 0), RightArm=(0, 78, 10), RightForeArm=(0, 0, 0), RightHand=(0, 0, 0),
               LeftArm=(0, 55, -20), Hips_loc=(0, 0, 0.02))),
        (26, P(Spine=(-12, 0, 0), Head=(-30, 0, 0), RightArm=(0, 84, 8), LeftArm=(0, 55, -20), Hips_loc=(0, 0, 0.03))),
        (34, P(Spine=(32, 0, 0), Spine1=(8, 0, 0), Head=(10, 0, 0), RightArm=(0, -30, 70), RightForeArm=(0, 0, 10), LeftArm=(0, 60, -25),
               LeftUpLeg=(-50, 0, 0), LeftLeg=(77, 0, 0), LeftFoot=(-27, 0, 0), RightUpLeg=(20, 0, 0), RightLeg=(34, 0, 0), RightFoot=(-30, 0, 0), Hips_loc=(0, -0.06, -0.2))),
        (46, P(Spine=(30, 0, 0), Spine1=(8, 0, 0), Head=(12, 0, 0), RightArm=(0, -32, 68), RightForeArm=(0, 0, 10), LeftArm=(0, 60, -25),
               LeftUpLeg=(-50, 0, 0), LeftLeg=(77, 0, 0), LeftFoot=(-27, 0, 0), RightUpLeg=(20, 0, 0), RightLeg=(34, 0, 0), RightFoot=(-30, 0, 0), Hips_loc=(0, -0.06, -0.2))),
        (62, P()),
    ],
    # Dagger stab: twist back and cock the arm, then lunge and thrust, recover.
    'Bandit@Stab': [
        (0, P()),
        (10, P(Spine=(4, 0, -18), Spine1=(0, 0, -8), RightArm=(0, -55, -35), RightForeArm=(0, 0, 80), RightHand=(0, -20, 0),
               LeftArm=(0, 50, -40), Hips_loc=(0, 0.04, -0.03), RightUpLeg=(10, 0, 0))),
        (16, P(Spine=(16, 0, 22), Spine1=(4, 0, 8), RightArm=(0, -12, 85), RightForeArm=(0, 0, 4), LeftArm=(0, 70, 20),
               LeftUpLeg=(-34, 0, 0), LeftLeg=(30, 0, 0), RightUpLeg=(22, 0, 0), Hips_loc=(0, -0.14, -0.07))),
        (22, P(Spine=(16, 0, 20), Spine1=(4, 0, 8), RightArm=(0, -14, 84), RightForeArm=(0, 0, 6), LeftArm=(0, 70, 20),
               LeftUpLeg=(-34, 0, 0), LeftLeg=(30, 0, 0), RightUpLeg=(22, 0, 0), Hips_loc=(0, -0.14, -0.07))),
        (36, P()),
    ],
}

# ── Generated clips: per-character posture style + shared motion generators ──
def S(base, **bones):  # set bones absolutely
    d = dict(base); d.update(bones); return d

def A(base, **bones):  # add to bones
    d = dict(base)
    for k, v in bones.items():
        d[k] = tuple(a + b for a, b in zip(d.get(k, (0, 0, 0)), v))
    return d

def crouch(thigh, shin, foot=None, drop=None):  # both legs bent, feet kept near the floor
    c = math.cos
    if drop is None: drop = 0.86 - 0.43 * (c(D(thigh)) + c(D(shin - thigh)))
    return dict(LeftUpLeg=(-thigh, 0, 0), RightUpLeg=(-thigh, 0, 0), LeftLeg=(shin, 0, 0), RightLeg=(shin, 0, 0),
                LeftFoot=(foot if foot is not None else -(shin - thigh), 0, 0), RightFoot=(foot if foot is not None else -(shin - thigh), 0, 0),
                Hips_loc=(0, 0, -drop))

STYLES = {
    'hunch': P(Spine=(14, 0, 0), Spine1=(6, 0, 0), Neck=(-10, 10, 0), Head=(-4, 6, 0), LeftArm=(0, 66, -14), RightArm=(0, -66, 14),
               LeftForeArm=(0, 0, -22), RightForeArm=(0, 0, 22)),
    'feral': P(Spine=(26, 0, 0), Spine1=(8, 0, 0), Neck=(-18, 0, 0), Head=(-14, 0, 0), LeftArm=(0, 66, -30), RightArm=(0, -66, 30),
               LeftForeArm=(0, 0, -30), RightForeArm=(0, 0, 30), LeftHand=(0, -15, 0), RightHand=(0, 15, 0), **crouch(25, 45)),
    'heavy': P(Spine=(-4, 0, 0), Neck=(8, 0, 0), LeftArm=(0, 58, -6), RightArm=(0, -58, 6), LeftForeArm=(0, 0, -16), RightForeArm=(0, 0, 16),
               LeftUpLeg=(0, -6, 0), RightUpLeg=(0, 6, 0)),
    'guard': P(Spine=(6, 0, -10), Head=(0, 0, 10), RightArm=(0, -62, 30), RightForeArm=(0, 0, 55), LeftArm=(0, 62, -38), LeftForeArm=(0, 0, -58),
               LeftUpLeg=(-10, 0, 0), RightUpLeg=(8, 0, 0), LeftLeg=(8, 0, 0), RightLeg=(6, 0, 0), Hips_loc=(0, 0, -0.02)),
    'relax': P(Spine=(2, 0, 0), Head=(4, 0, 0)),
    'sneak': P(Spine=(16, 0, 0), Head=(-12, 0, 0), RightArm=(0, -55, 35), RightForeArm=(0, 0, 50), LeftArm=(0, 64, -20), LeftForeArm=(0, 0, -30),
               **crouch(18, 34)),
    'scurry': P(Spine=(18, 0, 0), Neck=(-12, 0, 0), Head=(-8, 0, 0), LeftArm=(0, 60, -40), RightArm=(0, -60, 40), LeftForeArm=(0, 0, -95),
                RightForeArm=(0, 0, 95), **crouch(14, 26)),
}
# name: (style, walk(len, stride, knee, armswing, bounce), attack kind, extra clips)
CHARS = {
    'Zombie': ('hunch', None, 'claw', []),
    'Ghoul': ('feral', (28, 26, 40, 14, 0.04), 'claw', []),
    'Ghoul_Matron': ('hunch', (48, 18, 30, 8, 0.03), 'claw', ['Summon']),
    'Plague_Lord': ('heavy', (52, 16, 22, 10, 0.05), 'slam', []),
    'Golden_Goblin': ('scurry', (22, 22, 38, 0, 0.05), None, []),
    'Knight': ('guard', (40, 22, 30, 4, 0.03), 'sword', ['ShieldBash']),
    'Paladin': ('guard', (40, 22, 30, 4, 0.03), 'sword', ['ShieldBash']),
    'Archer': ('relax', (36, 24, 32, 16, 0.03), None, ['Shoot']),
    'QuestGiver': ('relax', (40, 20, 28, 18, 0.025), None, []),
    'Bandit': ('sneak', (32, 22, 34, 6, 0.025), None, ['Shoot']),
}

def g_idle(b):
    return [(0, b), (30, A(b, Spine=(-2.5, 0, 0), Head=(2, 2, 0), LeftArm=(0, -2, 0), RightArm=(0, 2, 0), Hips_loc=(0, 0, 0.006))), (60, b)]

def g_walk(b, L, stride, knee, arm, bounce):
    keys = []
    for i in range(9):
        p = i / 8; s, c = math.sin(2 * math.pi * p), math.cos(2 * math.pi * p)
        keys.append((round(L * p), A(b, LeftUpLeg=(-stride * s, 0, 0), RightUpLeg=(stride * s, 0, 0),
                                     LeftLeg=(knee * max(0, c), 0, 0), RightLeg=(knee * max(0, -c), 0, 0),
                                     LeftFoot=(-0.3 * knee * max(0, c), 0, 0), RightFoot=(-0.3 * knee * max(0, -c), 0, 0),
                                     LeftArm=(0, 0, arm * s), RightArm=(0, 0, arm * s),
                                     Hips=(0, 3 * s, 6 * s), Spine=(0, 0, -5 * s), Hips_loc=(0, 0, -bounce * s * s))))
    return keys

LUNGE = dict(LeftUpLeg=(-34, 0, 0), LeftLeg=(30, 0, 0), LeftFoot=(4, 0, 0), RightUpLeg=(22, 0, 0), RightLeg=(0, 0, 0), RightFoot=(0, 0, 0),
             Hips_loc=(0, -0.14, -0.07))

def g_attack(b, kind):
    if kind == 'claw':
        return [(0, b),
                (10, A(S(b, RightArm=(0, 30, -30), RightForeArm=(0, 0, 50)), Spine=(-8, 0, -16), Head=(-6, 0, 0))),
                (16, S(A(b, Spine=(16, 0, 22)), RightArm=(0, -40, 85), RightForeArm=(0, 0, 10), RightHand=(0, 20, 0), **LUNGE)),
                (22, S(A(b, Spine=(18, 0, 26)), RightArm=(0, -55, 70), RightForeArm=(0, 0, 20), **LUNGE)),
                (38, b)]
    if kind == 'slam':
        up = S(b, LeftArm=(0, -70, -10), RightArm=(0, 70, 10), LeftForeArm=(0, 0, -50), RightForeArm=(0, 0, 50))
        down = S(b, LeftArm=(0, 30, -70), RightArm=(0, -30, 70), LeftForeArm=(0, 0, -10), RightForeArm=(0, 0, 10), Spine=(34, 0, 0), Spine1=(8, 0, 0),
                 **crouch(22, 40))
        return [(0, b), (16, A(up, Spine=(-16, 0, 0), Head=(-12, 0, 0), Hips_loc=(0, 0, 0.02))), (24, down), (32, down), (50, b)]
    if kind == 'sword':
        return [(0, b),
                (12, S(A(b, Spine=(-8, 0, -20)), RightArm=(0, 70, -20), RightForeArm=(0, 0, 60))),
                (19, S(A(b, Spine=(18, 0, 26)), RightArm=(0, -20, 80), RightForeArm=(0, 0, 4), **LUNGE)),
                (25, S(A(b, Spine=(20, 0, 28)), RightArm=(0, -35, 70), RightForeArm=(0, 0, 8), **LUNGE)),
                (42, b)]

def g_extra(b, clip, name):
    if clip == 'ShieldBash':
        return [(0, b),
                (10, S(A(b, Spine=(0, 0, 16)), LeftArm=(0, 55, -45), LeftForeArm=(0, 0, -100))),
                (16, S(A(b, Spine=(12, 0, -22)), LeftArm=(0, 12, -82), LeftForeArm=(0, 0, -25), **LUNGE)),
                (22, S(A(b, Spine=(12, 0, -22)), LeftArm=(0, 12, -82), LeftForeArm=(0, 0, -25), **LUNGE)),
                (38, b)]
    if clip == 'Shoot' and name == 'Archer':
        aim = S(b, Spine=(0, 0, -30), Head=(0, 0, 28), LeftArm=(0, 0, -80), LeftForeArm=(0, 0, 0), RightArm=(0, 0, 75),
                RightForeArm=(0, 0, 70), LeftUpLeg=(-8, 0, 0), RightUpLeg=(8, 0, 0))
        drawn = S(aim, RightForeArm=(0, 0, 135))
        return [(0, b), (10, aim), (22, drawn), (32, drawn), (35, S(drawn, RightArm=(0, 20, 40), RightForeArm=(0, 0, 60))), (52, b)]
    if clip == 'Shoot':  # bandit: overhand dagger throw
        return [(0, b),
                (12, S(A(b, Spine=(-12, 0, -18)), RightArm=(0, 60, -40), RightForeArm=(0, 0, 90))),
                (18, S(A(b, Spine=(20, 0, 22)), RightArm=(0, -10, 85), RightForeArm=(0, 0, 0), RightHand=(0, -20, 0), **LUNGE)),
                (24, S(A(b, Spine=(20, 0, 22)), RightArm=(0, -30, 75), RightForeArm=(0, 0, 10), **LUNGE)),
                (40, b)]
    if clip == 'Summon':
        up = S(b, Spine=(-14, 0, 0), Head=(-26, 0, 0), LeftArm=(0, -55, -20), RightArm=(0, 55, 20), LeftForeArm=(0, 0, -10),
               RightForeArm=(0, 0, 10), Hips_loc=(0, 0, 0.02))
        return [(0, b), (18, up), (26, A(up, LeftArm=(0, -6, 0), RightArm=(0, 6, 0), Spine=(0, 3, 0))), (34, up),
                (42, S(b, Spine=(30, 0, 0), Head=(10, 0, 0), LeftArm=(0, 45, -60), RightArm=(0, -45, 60), LeftHand=(0, 30, 0),
                       RightHand=(0, -30, 0), **crouch(20, 36))),
                (50, S(b, Spine=(30, 0, 0), Head=(10, 0, 0), LeftArm=(0, 45, -60), RightArm=(0, -45, 60), **crouch(20, 36))),
                (66, b)]

def g_hit(b):
    hit = A(b, Spine=(-18, 0, 4), Spine1=(-6, 0, 0), Head=(-20, 10, 0), LeftArm=(0, -18, 10), RightArm=(0, 18, -10), Hips_loc=(0, 0.06, 0))
    return [(0, b), (5, hit), (12, A(b, Spine=(-6, 0, 0), Head=(-6, 4, 0), Hips_loc=(0, 0.02, 0))), (24, b)]

def g_death(b):
    limp = dict(LeftArm=(0, 60, 0), RightArm=(0, -60, 0), LeftForeArm=(0, 0, -10), RightForeArm=(0, 0, 10), LeftHand=(0, 0, 0), RightHand=(0, 0, 0))
    kneel = S(b, Spine=(20, 0, 0), Head=(16, 0, 0), **limp, **crouch(45, 90, drop=0.34))
    lying = S(b, Hips=(-88, 0, 0), Spine=(-4, 0, 0), Spine1=(0, 0, 0), Neck=(0, 0, 0), Head=(-6, 28, 0), LeftArm=(0, 20, 20), RightArm=(0, -20, -20),
              LeftForeArm=(0, 0, 0), RightForeArm=(0, 0, 0), LeftUpLeg=(-4, -8, 0), RightUpLeg=(-4, 8, 0), LeftLeg=(12, 0, 0), RightLeg=(4, 0, 0),
              LeftFoot=(-20, 0, 0), RightFoot=(-20, 0, 0), Hips_loc=(0, 0.35, -0.8))
    return [(0, b), (6, A(b, Spine=(-16, 0, 0), Head=(-18, 0, 0), Hips_loc=(0, 0.05, 0))), (20, kneel),
            (32, S(lying, Hips=(-60, 0, 0), LeftLeg=(40, 0, 0), RightLeg=(40, 0, 0), Hips_loc=(0, 0.25, -0.55))),
            (42, lying), (47, S(lying, Hips=(-84, 0, 0), Hips_loc=(0, 0.35, -0.76))), (52, lying), (64, lying)]

for _n, (_st, _walk, _atk, _extra) in CHARS.items():
    _b = STYLES[_st]
    CLIPS.setdefault(f'{_n}@Idle', g_idle(_b))
    if _walk: CLIPS.setdefault(f'{_n}@Walk', g_walk(_b, *_walk))
    if _atk: CLIPS.setdefault(f'{_n}@Attack', g_attack(_b, _atk))
    for _c in _extra: CLIPS.setdefault(f'{_n}@{_c}', g_extra(_b, _c, _n))
    CLIPS.setdefault(f'{_n}@Hit', g_hit(_b))
    CLIPS.setdefault(f'{_n}@Death', g_death(_b))

def load(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(cdir, name, name + '.fbx'))
    arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
    return arm, [o for o in bpy.data.objects if o.type == 'MESH'][0]

def keyclip(arm, keys):
    bones = arm.data.bones
    hh = bones['Hips'].head_local.z
    names = set(n for _, pose in keys for n in pose)
    for f, pose in keys:
        for n in names:
            if n == 'Hips_loc':
                v = Vector(pose.get(n, (0, 0, 0))) * hh
                pb = arm.pose.bones['Hips']
                pb.location = bones['Hips'].matrix_local.to_3x3().inverted() @ v
                pb.keyframe_insert('location', frame=f)
                continue
            x, y, z = pose.get(n, (0, 0, 0))
            B = bones[n].matrix_local.to_3x3()
            R = Matrix.Rotation(D(z), 3, 'Z') @ Matrix.Rotation(D(y), 3, 'Y') @ Matrix.Rotation(D(x), 3, 'X')
            pb = arm.pose.bones[n]
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = (B.inverted() @ R @ B).to_quaternion()
            pb.keyframe_insert('rotation_quaternion', frame=f)

def preview(arm, mesh, tag, length):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.color_type = 'TEXTURE'
    sc.render.resolution_x, sc.render.resolution_y = 200, 260
    sc.frame_set(0)  # measure standing height, not the last (possibly lying) pose
    bpy.context.view_layer.update()
    h = mesh.dimensions.z
    for ang, side in [(90, 's'), (35, 'q')]:
        cam = bpy.data.objects.new('cam', bpy.data.cameras.new('c'))
        sc.collection.objects.link(cam)
        a = math.radians(ang); r = h * 3.4
        cam.location = (r * math.sin(a), -r * math.cos(a), h * 0.6)
        cam.rotation_euler = (Vector((0, 0, h * 0.45)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        for i in range(8):
            sc.frame_set(round(i * length / 7))
            sc.render.filepath = os.path.join(pdir, f'{tag}_{side}{i}.png')
            bpy.ops.render.render(write_still=True)

for job in jobs:
    name, clip = job.split('@')
    keys = CLIPS[job]
    arm, mesh = load(name)
    if clip == 'Death':  # lying keys: drop the hips by however far the deformed mesh floats (body thickness differs per character)
        keyclip(arm, keys)
        bpy.context.scene.frame_set(keys[-1][0])
        ev = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
        lift = min((mesh.matrix_world @ v.co).z for v in ev.to_mesh().vertices) / arm.data.bones['Hips'].head_local.z
        ev.to_mesh_clear()
        arm.animation_data_clear()
        keys = [(f, A(p, Hips_loc=(0, 0, -lift)) if f >= 42 else p) for f, p in keys]
        print('GROUND', job, round(lift, 3))
    keyclip(arm, keys)
    length = keys[-1][0]
    sc = bpy.context.scene
    sc.render.fps = 30; sc.frame_start, sc.frame_end = 0, length
    arm.animation_data.action.name = clip
    preview(arm, mesh, job.replace('@', '_'), length)
    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True); mesh.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=os.path.join(odir, job + '.fbx'), use_selection=True, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0)
    print('EXPORTED', job, length)
