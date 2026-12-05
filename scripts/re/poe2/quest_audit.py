"""Walks the quest steps (QuestStates) of the given quests and names, for every flag a step needs, what sets it on our
server. The source of Agents/docs/poe2-quests-act1-2.md's "Set by" columns.

    python scripts/re/poe2/quest_audit.py [Quest row,...]          (default: the Act 1 and Act 2 quests)

Setters searched, in this order:
- npc / later / qobj: an NPCTalk option of a served NPC (data/poe2/server-objects.json, server-objects-later.json,
  quest-objects.json): its start flags, its finish flag, its other _5 flags ("sets") and its Script's SetQuestFlag( … );
- enter / granted: WorldAreas FlagOnEntered of an area, and the flags entering an area grants (quests.json "granted");
- held / used / offer / met: a quest item picked up or used (QuestItems), a reward offer taken (QuestRewardOffers
  QuestFlag), an NPC's met flag (NPCs QuestFlags);
- boss: a boss's kill flag (bosses.json, bosses-late.json);
- code: a string literal in the server's PoE2 code (the boss scripts' KillFlags, Poe2QuestTriggers.SeenFlags,
  Poe2QuestObjects, Poe2LaterQuests …), file names given.
A flag with none is printed "NONE": nothing on this server sets it (QuestStates still shows the next step whose flags
the player has).
"""
import collections
import glob
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

DATA = os.path.join(REPO, "data", "poe2")
ACT1_2 = [0, 1, 2, 4, 5, 6, 7, 8, 9, 10, 16, 17, 18, 19, 20, 23, 24, 25]


def setters():
    found = collections.defaultdict(set)

    def add(flag, src):
        if flag and flag != "NEVER_SET":
            found[flag].add(src)

    for name, origin in (("server-objects.json", "npc"), ("server-objects-later.json", "later"), ("quest-objects.json", "qobj")):
        path = os.path.join(DATA, name)
        if not os.path.exists(path):
            continue
        for o in json.load(open(path, encoding="utf-8")):
            for t in o.get("talk") or []:
                src = f"{origin}:{o['id'].split('/')[-1]}#{t['index']}"
                for f in (t.get("start") or []) + (t.get("sets") or []) + [t.get("finish")]:
                    add(f, src)
                for f in re.findall(r"SetQuestFlag\(\s*([\w\-]+)", t.get("script") or ""):
                    add(f, src + " script")
    q = json.load(open(os.path.join(DATA, "quests.json"), encoding="utf-8"))
    for area, v in q["areas"].items():
        for f in v.get("entered") or []:
            add(f, f"enter:{area}")
        for f in v.get("granted") or []:
            add(f, f"granted:{area}")
    for item, v in q["questItems"].items():
        add(v.get("held"), "held:" + item.split("/")[-1])
        add(v.get("used"), "used:" + item.split("/")[-1])
    for offer, v in q["rewardOffers"].items():
        add(v.get("taken"), "offer:" + offer)
    for npc, f in q["npcMetFlags"].items():
        add(f, "met:NPCs " + npc)
    for name, key in (("bosses.json", "bosses"), ("bosses-late.json", None)):
        path = os.path.join(DATA, name)
        if not os.path.exists(path):
            continue
        rows = json.load(open(path, encoding="utf-8"))
        for b in (rows[key] if key else rows):
            for k in ("killFlag", "questFlag", "seenFlag"):
                add(b.get(k), "boss:" + b["id"].split("/")[-1])
    code = collections.defaultdict(set)
    files = set(glob.glob(os.path.join(REPO, "src", "**", "*Poe2*.cs"), recursive=True))
    files |= set(glob.glob(os.path.join(REPO, "src", "**", "Poe2*.cs"), recursive=True))
    files |= set(glob.glob(os.path.join(REPO, "src", "GameServer.Core", "Protocol", "Instance", "Bosses", "*.cs")))
    for p in files:
        for m in re.findall(r'"([A-Za-z0-9_\-]+)"', open(p, encoding="utf-8").read()):
            code[m].add(os.path.basename(p))
    return found, code


def main():
    quests = [int(x) for x in sys.argv[1].split(",")] if len(sys.argv) > 1 else ACT1_2
    found, code = setters()
    qt, st, ft = dat.table("Quest"), dat.table("QuestStates"), dat.table("QuestFlags")
    for qi in quests:
        rows = sorted((r for r in st if r["Quest"] == qi), key=lambda r: -r["Order"])
        print(f"== {qi} {qt[qi]['Id']} '{qt[qi]['Name']}'")
        for r in rows:
            print(f"  [{r['_row']}] o{r['Order']}: {r['Text'][:90]!r}")
            for f in (ft[i]["Id"] for i in r["FlagsPresent"]):
                s, c = sorted(found.get(f, ())), sorted(code.get(f, ()))
                where = "; ".join(s[:4]) + (" | code: " + ", ".join(c[:4]) if c else "")
                print(f"      {f} <= {where or 'NONE'}")


if __name__ == "__main__":
    main()
