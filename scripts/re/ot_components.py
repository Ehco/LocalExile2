"""Parse and merge PoE2 object and item metadata from the local staging pipeline.

The caller supplies the decoded files. Common components keep parent-first order,
followed by client sections. Item types pass first=() to omit Positioned.
"""
import re


def extends_of(text):
    """Every metadata this .ot file extends, in file order; "nothing" marks the root and is dropped."""
    names = []
    for m in re.finditer(r'^\s*extends\s+(.+)$', text or "", re.M):
        for n in re.findall(r'"([^"]+)"', m.group(1)):
            if n != "nothing" and n not in names:
                names.append(n)
    return names


TOKEN = re.compile(r'"[^"]*"|\'[^\']*\'|[{}=]|[^\s{}=]+')


def parse(text):
    """-> {extends: [...], abstract, sections: [names], client: [names], server: [names]}"""
    toks = TOKEN.findall(re.sub(r"//[^\n]*", "", text))
    r = {"extends": [], "abstract": False, "sections": [], "client": [], "server": [], "version": None,
         "shared_states": [], "shared_timers": [], "transitionable": {}, "tags": [], "basic_actions": [],
         "client_transitionable": {}, "client_targetable": None, "life": {}, "positioned": {}, "animated": {},
         "quest_flag_states": [], "base_events": {}}
    i = 0

    def block(i):  # i at '{' -> index after matching '}', plus the names of sections directly inside
        assert toks[i] == "{", toks[i - 3:i + 3]
        depth, names, j = 1, [], i + 1
        while depth:
            t = toks[j]
            if t == "{":
                if depth == 1:
                    names.append(toks[j - 1])
                depth += 1
            elif t == "}":
                depth -= 1
            j += 1
        return j, names

    while i < len(toks):
        t = toks[i]
        if t == "version":
            r["version"] = toks[i + 1]; i += 2
        elif t == "abstract":
            r["abstract"] = True; i += 1
        elif t == "extends":
            r["extends"].append(toks[i + 1].strip("\"'")); i += 2
        elif i + 1 < len(toks) and toks[i + 1] == "{":
            j, inner = block(i + 1)
            if t in ("client", "server"):
                r[t] += inner
                if t == "client":
                    client_sections(toks[i + 2:j - 1], r)
            elif t != "GEAL":
                r["sections"].append(t)
                if t == "StateMachine":
                    state_machine(toks[i + 2:j - 1], r)
                elif t == "Transitionable":
                    top_level_keys(toks[i + 2:j - 1], r["transitionable"], ("num_states", "no_serialise"))
                elif t == "Life":
                    keys = {}
                    top_level_keys(toks[i + 2:j - 1], keys, ("corpse_usable", "prevent_corpse_sinking"))
                    # Unknown literals must not become true through Python's truthiness.
                    r["life"].update({k: {"true": True, "false": False}.get(v.lower()) for k, v in keys.items()})
                elif t == "Positioned":
                    # The quest-flag blocking keys (block_quest_flag … unblock_quest_flag_all) are Positioned type data the
                    # client parses itself (0x141de43f0) and applies against the player's quest flags.
                    top_level_keys(toks[i + 2:j - 1], r["positioned"], ("object_size", "blocking", "static", "block_league_flag",
                                                                         "block_quest_flag", "unblock_quest_flag",
                                                                         "block_quest_flag_all", "unblock_quest_flag_all"))
                elif t == "Animated":
                    top_level_keys(toks[i + 2:j - 1], r["animated"], ("animated_object",))
                elif t == "BaseEvents":
                    top_level_keys(toks[i + 2:j - 1], r["base_events"], ("server_only", "no_serialise", "serialisation_start_flag", "set_boss_checkpoint"))
                elif t == "Actor":  # basic actions (ActionTypes Ids): basic_action = "Emerge"
                    body = toks[i + 2:j - 1]
                    r["basic_actions"] += [body[k + 2].strip("\"'") for k in range(len(body) - 2)
                                           if body[k] == "basic_action" and body[k + 1] == "="]
                elif t == "Base":  # item tags (Tags.dat Ids) for mod spawn weights: tag = "wand"
                    body = toks[i + 2:j - 1]
                    r["tags"] += [body[k + 2].strip("\"'") for k in range(len(body) - 2) if body[k] == "tag" and body[k + 1] == "="]
            i = j
        else:
            i += 1
    return r


def state_machine(toks, r):
    """Networked StateMachine data (0x141e3ee40 reads it): `define_shared_state = "a; b = 2;"` -> [(a, 0), (b, 2)],
    `define_shared_timer = "t;"` -> [t]. Plain define_state / define_timer stay on the client. Only top-level
    tokens of the section: nested blocks (event handlers) are skipped. PoE2's define_shared_checkpoint_state is a
    shared state too (CourtGuardZombie's "dead": the client reads one, PORTING-POE2.md wave 20)."""
    depth = 0
    for k, t in enumerate(toks):
        if t == "{": depth += 1
        elif t == "}": depth -= 1
        elif depth == 0 and t in ("define_shared_state", "define_shared_checkpoint_state", "define_shared_timer") and k + 2 < len(toks) and toks[k + 1] == "=":
            for item in toks[k + 2].strip("\"'").split(";"):
                name, _, value = item.partition("=")
                name = name.strip()
                if not name:
                    continue
                if t == "define_shared_timer":
                    r["shared_timers"].append(name)
                else:
                    try:
                        v = int(value.strip() or 0)
                    except ValueError:
                        v = 0
                    r["shared_states"].append([name, v])
        # PoE2: per_player_quest_flag_state_<state>_<value> = "Flag" — the server sets the shared state to the value
        # when the player has the quest flag (PORTING-POE2.md wave 27).
        elif depth == 0 and t.startswith("per_player_quest_flag_state_") and k + 2 < len(toks) and toks[k + 1] == "=":
            state, _, value = t[len("per_player_quest_flag_state_"):].rpartition("_")
            if state and value.isdigit():
                r["quest_flag_states"].append([state, int(value), toks[k + 2].strip("\"'")])


def client_sections(toks, r):
    """The client block's Transitionable events (create_untransitioned, create_transitioned, on_transition: their script
    as one line of tokens) and Targetable's `targetable` key. Emerge monsters pause their emerge animation in
    create_untransitioned and are untargetable until on_transition (Gateway MonsterEmerge.cs)."""
    k = 0
    while k + 1 < len(toks):
        if toks[k] in ("Transitionable", "Targetable") and toks[k + 1] == "{":
            depth, j = 1, k + 2
            while j < len(toks) and depth:
                depth += {"{": 1, "}": -1}.get(toks[j], 0)
                j += 1
            body = toks[k + 2:j - 1]
            if toks[k] == "Targetable":
                keys = {}
                top_level_keys(body, keys, ("targetable",))
                if "targetable" in keys:
                    r["client_targetable"] = keys["targetable"].lower() != "false"
            else:
                for e in range(len(body) - 2):
                    if body[e] in ("create_untransitioned", "create_transitioned", "on_transition") and body[e + 1] == "="                             and body[e + 2] == "{":
                        depth, f = 1, e + 3
                        while f < len(body) and depth:
                            depth += {"{": 1, "}": -1}.get(body[f], 0)
                            f += 1
                        r["client_transitionable"][body[e]] = " ".join(body[e + 3:f - 1])
            k = j
        else:
            k += 1


def top_level_keys(toks, out, keys):
    """`key = value` pairs at the top level of a section (nested event blocks skipped)."""
    depth = 0
    for k, t in enumerate(toks):
        if t == "{": depth += 1
        elif t == "}": depth -= 1
        elif depth == 0 and t in keys and k + 2 < len(toks) and toks[k + 1] == "=":
            out[t] = toks[k + 2].strip("\"'")


def chain(type_path, files, seen=None):
    """Files of a type in load order (parents first)."""
    seen = seen or set()
    if type_path in seen or type_path == "nothing":
        return []
    seen.add(type_path)
    f = files.get(type_path)
    if f is None:
        return [(type_path, None)]
    out = []
    for p in f["extends"]:
        out += chain(p, files, seen)
    return out + [(type_path, f)]


def merge(type_path, files, otc, first=("Positioned",)):
    ch = chain(type_path, files)
    comps = list(first)
    for _, f in ch:
        for s in (f or {}).get("sections", []):
            if s not in comps:
                comps.append(s)
    read = len(comps)
    for p, f in ch:
        for s in (f or {}).get("client", []) + otc.get(p, []):
            if s not in comps:
                comps.append(s)
    # Shared states/timers in definition order, parents first; a redefinition keeps the first position and takes the
    # later default.
    states, timers = {}, []
    for _, f in ch:
        for name, v in (f or {}).get("shared_states", []):
            states[name] = v
        for name in (f or {}).get("shared_timers", []):
            if name not in timers:
                timers.append(name)
    # Transitionable (type +0xb0 = num_states; states run 1..num_states, num_states = fully transitioned): later files
    # in the chain override. Without the key the type's constructor (0x141e42d50) sets 2, and the key itself only takes
    # 2..127 (0x141e42a80), so 1 below means "not given": state 1 is then the untransitioned state, 2 the transitioned.
    trans = {}
    for _, f in ch:
        trans.update((f or {}).get("transitionable", {}))
    try:
        num_states = int(trans.get("num_states", 1))
    except ValueError:
        num_states = 1
    result = {"type": type_path, "chain": [p for p, _ in ch], "missing": [p for p, f in ch if f is None],
            "abstract": bool(files.get(type_path, {}).get("abstract")), "components": comps, "read": read,
            "positioned": {k: v for _, f in ch for k, v in (f or {}).get("positioned", {}).items()},
            # BaseEvents' server_only, no_serialise and serialisation_start_flag (later files override): a type with a start flag is
            # sent only to a character with that flag (FarrowTreeOfSoulsSummon: ExpeditionQuestCatacombsUnlocked).
            # set_boss_checkpoint marks the endgame maps' boss checkpoint (Checkpoint_Endgame_Boss).
            "base_events": {k: v for _, f in ch for k, v in (f or {}).get("base_events", {}).items()},
            "animated_object": next((f["animated"]["animated_object"] for _, f in reversed(ch)
                                     if f and "animated_object" in f.get("animated", {})), None),
            "shared_states": [[k, v] for k, v in states.items()], "shared_timers": timers,
            "quest_flag_states": [q for _, f in ch for q in (f or {}).get("quest_flag_states", [])],
            # The Actor's basic actions (ClientActor ctor 0x142192860 adds one skill per name, id = HASH16 & 0x3fff),
            # parents first: e.g. Monster.ot's Move, and "Emerge" for monsters that rise from the ground.
            "basic_actions": list(dict.fromkeys(a for _, f in ch for a in (f or {}).get("basic_actions", []))),
            # The client scripts of Transitionable (later files override each event) and Targetable's `targetable`
            # (null: not set, the component's default: targetable).
            "client_transitionable": {k: v for _, f in ch for k, v in (f or {}).get("client_transitionable", {}).items()},
            "client_targetable": next((f["client_targetable"] for _, f in reversed(ch)
                                       if f and f.get("client_targetable") is not None), None),
            "transitionable": {"num_states": num_states,
                               "no_serialise": str(trans.get("no_serialise", "false")).lower() == "true"}}
    if "Life" in comps[:read]:
        # Life type constructor 0x141e254f0, store 0x141e25645: e4..e7 = 00 00 00 01.
        # A missing parent can override these defaults; only subsequent explicit keys resolve that uncertainty.
        life = {"corpse_usable": True, "prevent_corpse_sinking": False}
        for _, f in ch:
            if f is None:
                life = dict.fromkeys(life)
            else:
                life.update(f.get("life", {}))
        # Life finalizer 0x141e66ec0 sets config+e6 when the type's component map contains Player.
        life["corpse_use_veto"] = True if "Player" in comps else (None if result["missing"] else False)
        result["life"] = life
    return result
