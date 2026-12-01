"""Self-check of animation_clips.py's ACT reader on the Flesh Larva's ACT (no game files needed).

    python scripts/re/poe2/test_animation_clips.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")

HuhuGrubLarvaeLarge.act (build 26744644, trimmed): its SpellProjectile exists only in `stance stance2`, the stance
MonsterVarieties gives the ranged larva (HuhuGrubLarvaeRanged1 Stance "stance2"); the client creates it in that stance.
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
_argv, sys.argv = sys.argv, sys.argv[:1]
import animation_clips as clips  # noqa: E402
sys.argv = _argv

LARVA_ACT = '''animated_object "Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeBig.ao"
{
	// mobile stance
	movement_speed 300
	Idle = "mobile_idle_01";
	Run = "mobile_walk_01";
	Melee = "mobile_attack_03_large";
	SpellAreaOfEffect = "static_flinch_01";

	stance stance2
	{
		// stationary stance
		movement_speed 0
		Idle = "static_idle_01";
		Run = "@Idle";
		SpellProjectile = "static_spell_projectile_01";
		SpellAreaOfEffect = "static_to_mobile_01_01";
	}

	stance stance3 "*"
	{
		Idle = "other_idle";
	}
}
'''


def keys_of(text, stance):
    toks = clips.tokens(text)
    keys, stance_keys = {}, {}
    clips.act_block(toks, toks.index("{") + 1, keys, stance, stance_keys)
    keys.update(stance_keys)
    return keys


class ActStances(unittest.TestCase):
    def test_without_a_stance_the_top_level_keys_only(self):
        keys = keys_of(LARVA_ACT, None)
        self.assertEqual(keys["Idle"]["pool"], [{"clip": "mobile_idle_01"}])
        self.assertEqual(keys["SpellAreaOfEffect"]["pool"], [{"clip": "static_flinch_01"}])
        self.assertNotIn("SpellProjectile", keys)

    def test_the_varietys_stance_replaces_its_keys_and_keeps_the_others(self):
        keys = keys_of(LARVA_ACT, "stance2")
        self.assertEqual(keys["SpellProjectile"]["pool"], [{"clip": "static_spell_projectile_01"}])
        self.assertEqual(keys["Idle"]["pool"], [{"clip": "static_idle_01"}])
        self.assertEqual(keys["SpellAreaOfEffect"]["pool"], [{"clip": "static_to_mobile_01_01"}])
        self.assertEqual(keys["Melee"]["pool"], [{"clip": "mobile_attack_03_large"}])   # inherited from outside the block
        self.assertEqual(keys["Run"].get("ref"), "Idle")

    def test_another_stance_block_with_a_wildcard_is_skipped(self):
        self.assertEqual(keys_of(LARVA_ACT, "stance2")["Idle"]["pool"], [{"clip": "static_idle_01"}])
        self.assertEqual(keys_of(LARVA_ACT, "stance3")["Idle"]["pool"], [{"clip": "other_idle"}])


if __name__ == "__main__":
    unittest.main()
