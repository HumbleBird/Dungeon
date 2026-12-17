# 플레이 통계 요약: Firebase에서 내보낸 runlogs.json 또는 이 기기의 runlog.jsonl
# 난이도별 판 수 · 승률 · 평균 시간/턴 · 턴당 처치 · 아군 손실을 보여 준다 (레벨 디자인 자료).
import json, sys
from collections import defaultdict

def load(path):
    text = open(path, encoding="utf-8").read().strip()
    if path.endswith(".jsonl"):
        return [json.loads(l) for l in text.splitlines() if l.strip()]
    data = json.loads(text) or {}
    return [run for user in data.values() for run in (user or {}).values()]

def main(path):
    runs = [r for r in load(path) if not r.get("test")]
    names = {0: "쉬움", 1: "보통", 2: "어려움"}
    by = defaultdict(list)
    for r in runs: by[r.get("difficulty", 1)].append(r)
    print(f"판 {len(runs)}개")
    for d in sorted(by):
        rs = by[d]; n = len(rs)
        avg = lambda k: sum(r.get(k, 0) for r in rs) / n
        kpt = sum(r.get("kills", 0) for r in rs) / max(1, sum(r.get("turns", 0) for r in rs))
        print(f"[{names.get(d, d)}] {n}판 · 승률 {100 * sum(r.get('win', False) for r in rs) / n:.0f}% · "
              f"평균 {avg('minutes'):.1f}분 {avg('turns'):.1f}턴 · 턴당 처치 {kpt:.2f} · 아군 손실 {avg('losses'):.1f} · 웨이브 {avg('waves'):.1f}")

if __name__ == "__main__":
    assert len(sys.argv) == 2, "사용법: python analyze_runlogs.py runlogs.json"
    main(sys.argv[1])
