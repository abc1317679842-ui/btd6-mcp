import asyncio
import unittest
from unittest.mock import patch
import agent_mcp as agent
from bridge import GameError

class NativeSoloMenuTests(unittest.TestCase):
    def test_actual_mcp_schema(self):
        tools={t.name:t for t in asyncio.run(agent.mcp.list_tools())}
        self.assertEqual(set(tools['native_menu_action'].inputSchema['required']),{'action','token'})
        self.assertTrue({'native_menu_state','menu_back','menu_state','finish_game'}<=tools.keys())

    @patch('agent_mcp.call')
    def test_complete_navigation_uses_explicit_fresh_state_and_action(self, rpc):
        for action in ('play','category:Expert','page_next','page_prev','dismiss_category_unlock','map:Example','difficulty:Hard','mode:Standard','menu_back'):
            rpc.reset_mock()
            agent.native_menu_state()
            agent.native_menu_action(action,'fresh')
            self.assertEqual(rpc.call_args_list[0].args,('native_menu_state',))
            self.assertEqual(rpc.call_args_list[1].args,('native_menu_action',))
            self.assertEqual(rpc.call_args_list[1].kwargs,{'action':action,'token':'fresh'})

    @patch('agent_mcp.call')
    def test_invalid_empty_never_submits(self,rpc):
        for action,token in (('', 'fresh'),('play','')):
            with self.assertRaises(GameError): agent.native_menu_action(action,token)
        rpc.assert_not_called()