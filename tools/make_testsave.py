"""Builds a small SCIENCE_SANDBOX test save for RealisticScience from an existing save.

Takes the game header, PARAMETERS, the 'start' tech node and two kerbals from a
donor save, and writes two hand-built vessels:
  * a station in Kerbin orbit: pod + battery + Mobile Processing Lab (+ solar, antenna)
    with the lab experiment 'mysteryGoo' selected  -> sample -> lab -> transmit chain
  * a probe landed on the Mun (placed next to a flag of the donor save)
    with the unmanned experiment 'ls_TELEMETRY' selected -> file -> transmit

Usage: python make_testsave.py <donor persistent.sfs> <output dir>
"""
import os
import random
import re
import sys

donor, outdir = sys.argv[1], sys.argv[2]
random.seed(20261010)

UT = 108000.0
lines = open(donor, encoding="utf-8-sig").read().split("\n")


# ---------------------------------------------------------------- raw block extraction
def blocks(lines, start, end):
    """Top-level child nodes of lines[start:end]: list of (name, i0, i1) where lines[i0:i1] is the whole node."""
    out, i = [], start
    while i < end:
        s = lines[i].strip()
        nxt = lines[i + 1].strip() if i + 1 < end else ""
        if nxt == "{" and s and "=" not in s:
            depth, j = 0, i + 1
            while j < end:
                t = lines[j].strip()
                if t == "{": depth += 1
                elif t == "}":
                    depth -= 1
                    if depth == 0: break
                j += 1
            out.append((s, i, j + 1))
            i = j + 1
        else:
            i += 1
    return out


top = blocks(lines, 0, len(lines))
game = next(b for b in top if b[0] == "GAME")
g0, g1 = game[1] + 2, game[2] - 1          # inside GAME { ... }
kids = blocks(lines, g0, g1)


def first_child_start():
    return min(k[1] for k in kids)


def vals(i0, i1):
    """key = value lines directly inside a node range (not inside child nodes)."""
    inner = blocks(lines, i0, i1)
    skip = set()
    for _, a, b in inner:
        skip.update(range(a, b))
    return [lines[i] for i in range(i0, i1) if i not in skip and "=" in lines[i]]


header = [l for l in vals(g0, g1)]
parameters = next(k for k in kids if k[0] == "PARAMETERS")
scenarios = [k for k in kids if k[0] == "SCENARIO"]
rnd = next(k for k in scenarios if any(l.strip() == "name = ResearchAndDevelopment" for l in lines[k[1]:k[1] + 8]))
rnd_kids = blocks(lines, rnd[1] + 2, rnd[2] - 1)
start_tech = next(k for k in rnd_kids if k[0] == "Tech" and any(l.strip() == "id = start" for l in lines[k[1]:k[1] + 5]))

roster = next(k for k in kids if k[0] == "ROSTER")
kerbals = blocks(lines, roster[1] + 2, roster[2] - 1)


def kerbal(trait):
    for name, a, b in kerbals:
        seg = lines[a:b]
        if any(l.strip() == "type = Crew" for l in seg) and any(l.strip() == "trait = " + trait for l in seg) \
                and any(l.strip() == "state = Available" for l in seg):
            return seg
    raise SystemExit("no available %s in donor" % trait)


def kerbal_name(seg):
    return next(l.split("=", 1)[1].strip() for l in seg if l.strip().startswith("name = "))


# a landed flag on the Mun (REF 2) to borrow coordinates / orientation from
fl = None
for name, a, b in blocks(lines, g0, g1):
    if name != "FLIGHTSTATE": continue
    for vname, va, vb in blocks(lines, a + 2, b - 1):
        seg = lines[va:vb]
        if vname == "VESSEL" and any(l.strip() == "type = Flag" for l in seg) \
                and any(l.strip() == "sit = LANDED" for l in seg) and any(l.strip() == "IDENT = Squad/Mun" for l in seg):
            fl = {l.split("=", 1)[0].strip(): l.split("=", 1)[1].strip() for l in vals(va + 2, vb - 1)}
            break
    break
if fl is None: raise SystemExit("no Mun flag in donor")
for k in ("lat", "lon", "alt", "rot"):
    assert k in fl, k


def u32():
    return random.randint(10 ** 9, 4 * 10 ** 9)


def pid():
    return "%032x" % random.getrandbits(128)


# ---------------------------------------------------------------- vessel building
def part(idx, name, pos, rot, mass, attN=(), srf=None, crew=(), res=(), modules="", attm=0):
    p = ["\tPART", "\t{",
         "\t\tname = %s" % name, "\t\tcid = %d" % u32(), "\t\tuid = %d" % u32(), "\t\tmid = 1000001",
         "\t\tpersistentId = %d" % u32(), "\t\tlaunchID = 1", "\t\tparent = %d" % (0 if idx == 0 else PARENT[idx]),
         "\t\tposition = %s" % ",".join(map(str, pos)), "\t\trotation = %s" % ",".join(map(str, rot)),
         "\t\tmirror = 1,1,1", "\t\tsymMethod = Radial", "\t\tistg = -1", "\t\tresPri = 0", "\t\tdstg = 0",
         "\t\tsqor = -1", "\t\tsepI = -1", "\t\tsidx = -1", "\t\tattm = %d" % attm,
         "\t\tsrfN = %s" % ("srfAttach, %d" % srf if srf is not None else ", -1")]
    for n, other in attN:
        p.append("\t\tattN = %s, %d" % (n, other))
    p += ["\t\tmass = %s" % mass, "\t\tshielded = False", "\t\ttemp = 300", "\t\ttempExt = 300", "\t\ttempExtUnexp = 4",
          "\t\texpt = 0.5", "\t\tstate = 0", "\t\tattached = True", "\t\tautostrutMode = Off",
          "\t\trigidAttachment = False", "\t\tflag = Squad/FlagsAgency/NASA", "\t\trTrf = %s" % name, "\t\tmodCost = 0"]
    for c in crew:
        p.append("\t\tcrew = %s" % c)
    p += ["\t\tEVENTS", "\t\t{", "\t\t}", "\t\tACTIONS", "\t\t{", "\t\t}", "\t\tPARTDATA", "\t\t{", "\t\t}"]
    if modules:
        p.append(modules.rstrip("\n"))
    for rname, amount in res:
        p += ["\t\tRESOURCE", "\t\t{", "\t\t\tname = %s" % rname, "\t\t\tamount = %s" % amount,
              "\t\t\tmaxAmount = %s" % amount, "\t\t\tflowState = True", "\t\t\tisTweakable = True",
              "\t\t\thideFlow = False", "\t\t\tisVisible = True", "\t\t\tflowMode = Both", "\t\t}"]
    p.append("\t}")
    return "\n".join(p)


def module(name, **kv):
    m = ["\t\tMODULE", "\t\t{", "\t\t\tname = %s" % name, "\t\t\tisEnabled = True"]
    m += ["\t\t\t%s = %s" % (k, v) for k, v in kv.items()]
    m += ["\t\t\tstagingEnabled = True", "\t\t\tEVENTS", "\t\t\t{", "\t\t\t}", "\t\t\tACTIONS", "\t\t\t{", "\t\t\t}",
          "\t\t\tUPGRADESAPPLIED", "\t\t\t{", "\t\t\t}", "\t\t}"]
    return "\n".join(m)


def vessel(name, vtype, sit, parts, orbit, extra):
    v = ["\tVESSEL", "\t{",
         "\t\tpid = %s" % pid(), "\t\tpersistentId = %d" % u32(), "\t\tname = %s" % name, "\t\ttype = %s" % vtype,
         "\t\tsit = %s" % sit, "\t\tlanded = %s" % ("True" if sit == "LANDED" else "False"),
         "\t\tskipGroundPositioning = False", "\t\tskipGroundPositioningForDroppedPart = False",
         "\t\tvesselSpawning = %s" % ("True" if sit == "LANDED" else "False"),
         "\t\tlaunchedFrom = LaunchPad", "\t\tlandedAt = ", "\t\tdisplaylandedAt = ", "\t\tsplashed = False",
         "\t\tmet = 0", "\t\tlct = %s" % UT, "\t\tlastUT = %s" % UT, "\t\tdistanceTraveled = 0", "\t\troot = 0"]
    v += ["\t\t%s = %s" % kv for kv in extra]
    v += ["\t\tCoM = 0,0,0", "\t\tstg = 0", "\t\tprst = False", "\t\tref = 0", "\t\tctrl = True",
          "\t\tPQSMin = 2", "\t\tPQSMax = 9", "\t\tGroupOverride = 0",
          "\t\tOverrideDefault = False,False,False,False", "\t\tOverrideActionControl = 0,0,0,0",
          "\t\tOverrideAxisControl = 0,0,0,0", "\t\tOverrideGroupNames = ,,,", "\t\taltDispState = DEFAULT",
          "\t\tcPch = 0", "\t\tcHdg = 0", "\t\tcMod = 0"]
    v += ["\t\tORBIT", "\t\t{"] + ["\t\t\t%s = %s" % kv for kv in orbit] + ["\t\t}"]
    v += ["\t\tACTIONGROUPS", "\t\t{"] + ["\t\t\t%s = False, 0" % g for g in
          ["Stage", "Gear", "Light", "RCS", "SAS", "Brakes", "Abort"] + ["Custom%02d" % i for i in range(1, 11)]] + ["\t\t}"]
    v += ["\t\tDISCOVERY", "\t\t{", "\t\t\tstate = -1", "\t\t\tlastObservedTime = 0", "\t\t\tlifetime = Infinity",
          "\t\t\trefTime = Infinity", "\t\t\tsize = 2", "\t\t}",
          "\t\tFLIGHTPLAN", "\t\t{", "\t\t}",
          "\t\tCTRLSTATE", "\t\t{", "\t\t\tpitch = 0", "\t\t\tyaw = 0", "\t\t\troll = 0", "\t\t\ttrimPitch = 0",
          "\t\t\ttrimYaw = 0", "\t\t\ttrimRoll = 0", "\t\t\tmainThrottle = 0", "\t\t}",
          "\t\tVESSELMODULES", "\t\t{", "\t\t}"]
    body = "\n".join(v)
    # parts are indented one level deeper than the vessel body
    body += "\n" + "\n".join(("\t" + l for l in parts.split("\n")))
    return body + "\n\t}"


scientist = kerbal("Scientist")
pilot = kerbal("Pilot")
sci_name, pilot_name = kerbal_name(scientist), kerbal_name(pilot)

# ---- station: 0 pod, 1 battery, 2 lab, 3/4 gigantor panels, 5 HG-5
POD_BOTTOM, BAT_TOP, BAT_BOTTOM, LAB_TOP = -0.4050379, 0.1108553, -0.1108553, 1.825
y_bat = POD_BOTTOM - BAT_TOP
y_lab = y_bat + BAT_BOTTOM - LAB_TOP
PARENT = {1: 0, 2: 1, 3: 2, 4: 2, 5: 0}
station_parts = "\n".join([
    part(0, "mk1pod.v2", (0, 0, 0), (0, 0, 0, 1), 0.8, attN=[("bottom", 1)], crew=[pilot_name],
         res=[("ElectricCharge", 50)]),
    part(1, "batteryBank", (0, round(y_bat, 6), 0), (0, 0, 0, 1), 0.05, attN=[("top", 0), ("bottom", 2)],
         res=[("ElectricCharge", 1000)]),
    part(2, "Large.Crewed.Lab", (0, round(y_lab, 6), 0), (0, 0, 0, 1), 3.5, attN=[("top", 1)], crew=[sci_name],
         modules=module("RealisticConfigure", slot0="mysteryGoo")),
    part(3, "largeSolarPanel", (1.25, round(y_lab, 6), 0), (0, 1, 0, 0), 0.3, srf=2, attm=1,
         modules=module("ModuleDeployableSolarPanel", deployState="EXTENDED")),
    part(4, "largeSolarPanel", (-1.25, round(y_lab, 6), 0), (0, 0, 0, 1), 0.3, srf=2, attm=1,
         modules=module("ModuleDeployableSolarPanel", deployState="EXTENDED")),
    part(5, "HighGainAntenna5", (0.62, 0, 0), (0, 0, -0.70710678, 0.70710678), 0.07, srf=0, attm=1),
])
station = vessel(
    "RealisticScience Station", "Station", "ORBITING", station_parts,
    orbit=[("SMA", 800000), ("ECC", 0.0001), ("INC", 0.1), ("LPE", 0), ("LAN", 0), ("MNA", 0),
           ("EPH", UT), ("REF", 1), ("IDENT", "Squad/Kerbin")],
    extra=[("lat", 0), ("lon", 0), ("alt", 200000), ("hgt", -1), ("nrm", "0,1,0"), ("rot", "0,0,0,1")])

# ---- Mun probe: 0 Octo2, 1 HG-5, 2/3 flat solar panels
PARENT = {1: 0, 2: 0, 3: 0}
lon = float(fl["lon"]) + 0.0004     # ~1.4 m east of the flag
probe_parts = "\n".join([
    part(0, "probeCoreOcto2.v2", (0, 0, 0), (0, 0, 0, 1), 0.04, res=[("ElectricCharge", 5)],
         modules=module("RealisticConfigure", slot0="ls_TELEMETRY")),
    part(1, "HighGainAntenna5", (0.3, 0, 0), (0, 0, -0.70710678, 0.70710678), 0.07, srf=0, attm=1),
    part(2, "solarPanels5", (0, 0, 0.3), (0, 0, 0, 1), 0.005, srf=0, attm=1,
         modules=module("ModuleDeployableSolarPanel", deployState="EXTENDED")),
    part(3, "solarPanels5", (0, 0, -0.3), (0, 1, 0, 0), 0.005, srf=0, attm=1,
         modules=module("ModuleDeployableSolarPanel", deployState="EXTENDED")),
])
probe = vessel(
    "RealisticScience Mun Probe", "Probe", "LANDED", probe_parts,
    orbit=[("SMA", 101385.58114128932), ("ECC", 0.99999999999999989), ("INC", 77.55), ("LPE", 90), ("LAN", 210.08),
           ("MNA", 3.14159265), ("EPH", UT), ("REF", 2), ("IDENT", "Squad/Mun")],
    extra=[("lat", fl["lat"]), ("lon", lon), ("alt", fl["alt"]), ("hgt", 0.6),
           ("nrm", "0,1,0"), ("rot", fl["rot"])])

# ---------------------------------------------------------------- assemble the save
def retab(seg_lines, base=1):
    """Donor blocks are already tab-indented one level inside GAME; keep them as is."""
    return "\n".join(seg_lines)


out = ["GAME", "{"]
skip_keys = {"scene", "Title", "persistentTimestamp", "launchID"}
for l in header:
    key = l.split("=", 1)[0].strip()
    if key in skip_keys: continue
    out.append(l)
out += ["\tTitle = RealisticScience Test (SCIENCE_SANDBOX)", "\tscene = 5", "\tlaunchID = 1"]
out.append(retab(lines[parameters[1]:parameters[2]]))
out += ["\tSCENARIO", "\t{", "\t\tname = ResearchAndDevelopment", "\t\tscene = 7, 8, 5, 6", "\t\tsci = 300"]
out.append(retab(lines[start_tech[1]:start_tech[2]]))
out += ["\t}"]
out += ["\tFLIGHTSTATE", "\t{", "\t\tversion = 1.12.5", "\t\tUT = %s" % UT, "\t\tactiveVessel = 0",
        station, probe, "\t}"]
out += ["\tROSTER", "\t{"]
for seg, nm in ((pilot, pilot_name), (scientist, sci_name)):
    seg = [("\t\tstate = Assigned" if l.strip() == "state = Available" else l) for l in seg]
    seg = [("\t" + l if not l.startswith("\t\t") else l) for l in seg] if False else seg
    out.append("\n".join(seg))
out += ["\t}", "\tMESSAGESYSTEM", "\t{", "\t}", "}"]

os.makedirs(outdir, exist_ok=True)
with open(os.path.join(outdir, "persistent.sfs"), "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(out) + "\n")
print("wrote", os.path.join(outdir, "persistent.sfs"))
