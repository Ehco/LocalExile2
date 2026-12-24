"""Self-check of animation_clips.py's ACT reader on the Flesh Larva's ACT (no game files needed).

    python scripts/re/poe2/test_animation_clips.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")

HuhuGrubLarvaeLarge.act (build 26744644, trimmed): its SpellProjectile exists only in `stance stance2`, the stance
MonsterVarieties gives the ranged larva (HuhuGrubLarvaeRanged1 Stance "stance2"); the client creates it in that stance.
"""
import os
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
_argv, sys.argv = sys.argv, sys.argv[:1]
import animation_clips as clips  # noqa: E402
import player_clips as player  # noqa: E402
sys.argv = _argv


class TravelTest(unittest.TestCase):
    def test_full_clip_uses_rig_frames_and_interpolates_each_variant(self):
        rig = '"slam"\nonce\n1\n0\n3 0 10 40\n"slam_step"\nloop\n1\n0\n2 0 60'
        anims = {name: dict(begin=None, end=None, of=None) for name in ("slam", "slam_step")}
        with patch.dict(player._travel, clear=True), patch.object(clips, "read_text", return_value=rig):
            travel = player.travel_of(anims, "test.amd", "slam")
        self.assertEqual([0, 5, 10, 25, 40], travel["still"][::5])
        self.assertEqual([3 * i for i in range(21)], travel["step"])
        self.assertNotIn("moving", travel)

    def test_sliced_or_short_clips_do_not_inherit_full_travel(self):
        with patch.object(player, "amd_travel", return_value={"long": [0, 40], "short": [0, 5]}):
            for name, end in (("long", 0.5), ("short", None)):
                anims = {"slam": dict(begin=None, end=end, of=name)}
                self.assertIsNone(player.travel_of(anims, "test.amd", "slam"))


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


FROG_ACT = '''animated_object "Metadata/Monsters/Frog/Frog.ao"
{
	Idle = "idle";
	Melee = "attack1";
	then "attack2";

	LeapSlam = "leapslam" ;
	SpellAreaOfEffectFire = "@SpellAreaOfEffect";
	SpellAreaOfEffect = "attack2";
}
movement_speed 240
action_set monster
'''

PROWLER_ACT = '''animated_object "Metadata/Monsters/Werewolves/WerewolfProwler.ao"
{
	movement_speed 400
	Run = "run_01" ;
	stance stance2
	{
		movement_speed 800
		Run = "charge_01";
	}
}
'''

PROWLER_AO = '''AnimationController
{
	metadata = "Art/Models/MONSTERS/WerewolfProwler/rig.amd"
	view_of = "run_01"
		view_name = "temp_strafe_left_01"
		view_begin = 220
		view_end = 999
		view_blend_in_time = 250
	view_of = "charge_01"
		view_name = "temp_charge_end_01"
		view_end = 528
	view_of = "howl_01"
		view_name = "howl_01b"
	animations = '[ { "name": "howl_01a", "events": [] } ]'
}
'''


class ActStatementsAndViews(unittest.TestCase):
    def test_a_statement_then_is_a_further_part_of_the_key_before_it(self):
        keys = clips.act_keys_of_text(FROG_ACT)
        self.assertEqual(keys["Melee"]["pool"], [{"clip": "attack1"}])
        self.assertEqual(keys["Melee"]["then"], [[{"clip": "attack2"}]])
        self.assertNotIn("then", keys["LeapSlam"])
        self.assertEqual(keys["SpellAreaOfEffectFire"]["pool"], [{"clip": "attack2"}])   # @ resolved after the block

    def test_movement_speed_in_and_after_the_block_and_per_stance(self):
        self.assertEqual(clips.act_movement_speed(FROG_ACT), 240.0)
        self.assertEqual(clips.act_movement_speed(PROWLER_ACT), 400.0)
        self.assertEqual(clips.act_movement_speed(PROWLER_ACT, "stance2"), 800.0)
        self.assertEqual(clips.act_movement_speed(PROWLER_ACT, "stance3"), 400.0)

    def test_statement_views_in_ms(self):
        views = clips.text_views(clips.block(PROWLER_AO, "AnimationController"))
        self.assertEqual(views["temp_strafe_left_01"], {"of": "run_01", "begin": 220, "end": 999})
        self.assertEqual(views["temp_charge_end_01"], {"of": "charge_01", "end": 528})
        self.assertEqual(views["howl_01b"], {"of": "howl_01"})
        self.assertNotIn("howl_01a", views)


if __name__ == "__main__":
    unittest.main()
