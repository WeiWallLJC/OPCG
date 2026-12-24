"""Small collection entry point for validating a future policy, never trains weights."""
import json
import secrets
import uuid
from datetime import datetime, timezone

from cardlab import ROOT, Client, rollout
from example import SAMPLES, random_policy


def main():
    options = {str(n): sample for n, sample in enumerate(SAMPLES, 1)}
    for n, sample in options.items():
        print(f"{n}. {SAMPLES[sample]}")
    while True:
        number = input("选择卡组，回车默认 1。").strip() or "1"
        if number in options:
            sample = options[number]
            break
        print("请使用上方编号。")
    n = int(input("输入对局数，回车默认 4 局。只生成随机动作测试档，不训练模型。") or "4")
    if n <= 0:
        return
    match = uuid.uuid4().hex[:12]
    base = ROOT / "logs" / "private" / ("random-" + match)
    base.mkdir(parents=True, exist_ok=False)
    print("私密目录", base)
    with Client() as c:
        for i in range(n):
            seed = secrets.randbelow(2**31)
            state = c.new("table", seed=seed, first=i%2, sample=sample)
            end, played = rollout(c, "table", state,
                                  (random_policy(secrets.randbits(64)), random_policy(secrets.randbits(64))))
            replay = c.replay("table")
            if c.load("verify",replay) != end:
                raise RuntimeError("复算不一致，已停止")
            c.drop("verify")
            c.drop("table")
            dest = base / f"{i:06d}.json"
            temp = dest.with_suffix(".tmp")
            temp.write_text(json.dumps(replay, ensure_ascii=False, allow_nan=False, separators=(",", ":")), encoding="utf-8")
            temp.replace(dest)
            with (base / "index.jsonl").open("a", encoding="utf-8") as log:
                print(json.dumps(dict(episode=f"{match}-{i}",file=dest.name, rules=replay["rules"], first=i%2,
                                      time=datetime.now(timezone.utc).isoformat(), sample=sample,
                                      leaders=[d["leader"] for d in replay["setup"]["decks"]],
                                      source="simulation", policy="uniform-v1", steps=len(played),
                                      winner=end["winner"],reason=end["reason"])), file=log)
            print(f"{i+1} / {n}  ·  {len(played)} 步  ·  已复算并保存", flush=True)


if __name__ == "__main__":
    main()
