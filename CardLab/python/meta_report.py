"""Rebuild the offline environment page. Never start or update training."""
import argparse
import json
import re

from cardlab import ROOT
from learner import metaarchive
from learner.metareport import publish


def select(runs, name):
    if name:
        if not re.fullmatch("[a-zA-Z0-9_-]{1,48}", name):
            raise ValueError("训练编号无效")
        candidates = [runs / name]
    else:
        candidates = [folder for folder in runs.iterdir() if folder.is_dir()]
    folders = []
    for folder in candidates:
        if folder.resolve() != folder:
            continue
        paths = (folder / metaarchive.ARCHIVE, folder / "latest.pt")
        if paths[0].is_file() or paths[1].is_file() and (folder / "metrics.json").is_file():
            folders.append((max(p.stat().st_mtime_ns for p in paths if p.is_file()), folder))
    if not folders:
        raise ValueError("没有找到记录。请先用 04 AI训练 完成至少一批自对弈。")
    return max(folders)[1]


def read(folder):
    path = folder / "latest.pt"
    if not path.is_file():
        data = json.loads((folder / metaarchive.ARCHIVE).read_text("utf-8"))
        if data["version"] != metaarchive.VERSION or data["run"] != folder.name:
            raise ValueError("环境档版本或编号不一致")
        return data
    state = metaarchive.read_state(path)
    template = None
    if state.get("environment") is None:
        from train import deck_identity
        from cardlab import Client
        with Client() as client:
            setups, _, identity = deck_identity(client, state["decks"])
            exam = setups
            if state.get("eval_decks"):
                exam, _, check = deck_identity(client, state["eval_decks"])
                identity.update(eval_decks=check["decks"], eval_definitions=check["definitions"])
            if metaarchive.pool_id(identity) != metaarchive.pool_id(state):
                raise ValueError("旧构筑或规则已改变，不能把战绩套在新构筑上")
            template = metaarchive.create(folder.name, state, setups, exam)
    return metaarchive.from_state(folder, state, template)


def main():
    parser = argparse.ArgumentParser(description="重新生成环境分析，不训练、不修改存档。")
    parser.add_argument("--run", help="训练编号，默认最近一轮")
    args = parser.parse_args()
    folder = select(ROOT / "runs", args.run)
    for _ in range(2):
        data = read(folder)
        # A training batch can finish while manual regeneration is in progress.
        publish(folder, data, save_archive=False)
        metrics = folder / "metrics.json"
        if not metrics.exists() or json.loads(metrics.read_text("utf-8"))["games"] <= data["games"]:
            break
    print(f"{folder.name} 已完成 {data['games']} 局，环境分析已刷新。")
    print(folder.parent / "环境分析" / "环境分析.html")


if __name__ == "__main__":
    main()
