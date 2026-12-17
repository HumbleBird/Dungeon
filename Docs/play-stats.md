# 플레이 통계 (레벨 디자인 자료)

판이 끝날 때마다 한 줄이 Firebase Realtime Database `runlogs/{uid}/{자동 키}`에 쌓인다.
- 보내는 조건: Google 로그인 + AccountConfig에 Firebase 설정 + 설정 화면의 "플레이 통계 보내기"가 켜짐(기본 켜짐).
- 내용: 날짜, 승패, 분, 턴, 턴당 초, 층 수, 처치, 보스 깬 턴/분, 아군 손실, 난이도, 테마 방 수, 게임 버전, 지도자, 웨이브 수, 남은 적, 남은 아군, 최고 레벨, 플랫폼.
- 이름 · 이메일 · 기기 정보는 보내지 않는다. 계정 삭제 때 함께 지운다.
- 이 기기의 기록은 `%USERPROFILE%/AppData/LocalLow/BubbleStudio/Dungeon/runlog.jsonl`에도 남는다.

## Firebase 규칙 (Realtime Database → 규칙 탭에 붙여 넣고 게시)
```json
{
  "rules": {
    "saves": {
      "$uid": {
        ".read": "auth != null && auth.uid === $uid",
        ".write": "auth != null && auth.uid === $uid"
      }
    },
    "runlogs": {
      "$uid": {
        ".read": false,
        ".write": "auth != null && auth.uid === $uid"
      }
    }
  }
}
```
유저는 자기 기록을 쓰기만 하고 읽지는 못한다. 개발자는 Firebase 콘솔에서 본다.

## 분석
1. Firebase 콘솔 → Realtime Database → `runlogs` 줄의 ⋮ → **JSON 내보내기** → `runlogs.json` 저장
2. `python Tools/analyze_runlogs.py runlogs.json` (이 기기 기록만 보려면 `runlog.jsonl` 경로를 넣어도 됨)
