"""Offline integration checks for the main-menu permanent XP entry point."""
from pathlib import Path
import unittest
from unittest.mock import patch
import agent_mcp as agent

ROOT=Path(__file__).resolve().parents[1]

class MainXpReadinessTests(unittest.TestCase):
    def test_independent_production_ready_guard(self):
        main=(ROOT/'mod'/'MainMonkeyXp.cs').read_text(encoding='utf-8')
        self.assertIn('private bool MainXpReady(MainMenu main)',main)
        self.assertIn('Require(MainXpReady(main)',main)
        self.assertNotIn('Require(MainReady()',main)
        self.assertIn('Usable(main.playBtn),Usable(main.monkeysBtn)',main)
        self.assertIn('selectedCouchMode==true',main)
        self.assertIn('MainXpContext(CurrentMenu)',main)

    @patch('agent_mcp.call')
    def test_native_main_xp_entry_and_return(self,rpc):
        agent.monkeys('open')
        agent.monkeys('list')
        agent.monkeys('inspect','DartMonkey')
        agent.main_tower_xp_state()
        agent.main_tower_xp_action('learn:upgrade','fresh')
        agent.monkeys('back')
        self.assertEqual([x.args[0] for x in rpc.call_args_list],['monkeys','monkeys','monkeys','main_tower_xp_state','main_tower_xp_action','monkeys'])
        self.assertEqual(rpc.call_args_list[0].kwargs,{'action':'open','id':None})
        self.assertEqual(rpc.call_args_list[-1].kwargs,{'action':'back','id':None})