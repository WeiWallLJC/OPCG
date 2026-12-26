"""Exercise the throwaway verification runner without touching a published model."""
import json
import unittest
import torch

from cardlab import Client
from learner.model import Network
from test_sequence_scene import evaluate
from verify_learning import learn_copy, markdown, display_names


class TrainingCopy(unittest.TestCase):
    def test_learn_from_confirmed_steps_on_a_copy_and_render_evidence(self):
        torch.set_num_threads(1)
        with Client() as c:
            game=evaluate(c,adaptive=True)
        parent=Network()
        old={k:t.detach().clone() for k,t in parent.state_dict().items()}
        candidate,metrics,alignment=learn_copy(parent,[game],27,6)
        self.assertIsNot(parent,candidate)
        for k,t in parent.state_dict().items():
            torch.testing.assert_close(t,old[k])
        self.assertEqual(alignment["total"],2)
        self.assertEqual(metrics["preferences"],2)
        self.assertEqual(metrics["covered"],2)
        info=game.examples[-1][-1]
        row=dict(info,before="结束回合",after="贴咚",played="贴咚",suggestion="贴咚",
                 leader="OP17-039",vs="OP08-058")
        data=dict(model="test",seeds=[4],counts=dict(game.counts),alignment=alignment,
                  names=display_names([]),examples=[row],transfer=dict(
                      result=dict(pairs=1,wins=1,split=1,swept=0,sweep=0),
                      decisions=dict(positions=1,changed=1,changed_kind=1),
                      excluded=["A","B"],leaders=["C","D"]))
        result=markdown(json.loads(json.dumps(data)))
        self.assertIn("洛克斯",result)
        self.assertIn("布琳",result)
        self.assertIn("追加了独立检查",result)
        self.assertIn("复测原开头",result)


if __name__=="__main__":
    unittest.main()
