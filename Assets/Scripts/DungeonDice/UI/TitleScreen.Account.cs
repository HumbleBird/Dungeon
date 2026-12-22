using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 타이틀: 계정 만들기(처음 시작 시 Google 로그인 / 게스트) · 내 계정 · 업데이트 화면.
    /// </summary>
    public partial class TitleScreen
    {
        /// <summary>오른쪽 위 버전 막대 아래: 계정 이름(누르면 내 계정)과 새 버전 알림(누르면 업데이트).</summary>
        void DrawAccountAndUpdate(Rect verBar, float k)
        {
            if (page == Page.Login) return;
            float y = verBar.yMax + 12f * k;
            if (Account.HasAccount)
            {
                var r = new Rect(verBar.x, y, verBar.width, 30f * k);
                bool hover = r.Contains(Event.current.mousePosition);
                UiTex.Fill(r, new Color(0f, 0f, 0f, hover ? 0.65f : 0.45f));
                var st = new GUIStyle(krStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 15 };
                LocGUI.Label(r, $"<color=#ffffff>{Account.DisplayName}</color>  <color=#bbbbbb>({Account.Current.ProviderName})</color>", st);
                if (LocGUI.Button(r, GUIContent.none, GUIStyle.none)) { nickInput = Account.DisplayName; accountError = null; accountDeleteAsk = false; page = Page.Account; AudioManager.Sfx(Sounds.Click); }
                y += 38f * k;
            }
            var us = Updater.Current;
            if (us == Updater.State.Available || us == Updater.State.Downloading || us == Updater.State.Ready)
            {
                var r = new Rect(verBar.x, y, verBar.width, 44f * k);
                string label = us == Updater.State.Downloading ? $"DOWNLOAD {Mathf.RoundToInt(Updater.Progress * 100)}%" : us == Updater.State.Ready ? "INSTALL UPDATE" : $"UPDATE {Updater.Latest?.version}";
                if (MenuButton(r, label, true)) { page = Page.Update; AudioManager.Sfx(Sounds.Click); }
            }
        }

        // ── 계정 만들기 ───────────────────────────────────
        void DrawLoginPage(float x, float y, float w, float k)
        {
            var cfg = AccountConfig.Current;
            LocGUI.Label(new Rect(x, y, w, 50), "처음 오셨군요! 플레이할 개인 계정을 만들어 주세요.\n진행(캠프·업적·저장)은 이 계정으로 이어집니다.", krSmall);
            y += 64;
            LocGUI.Label(new Rect(x, y, w, 24), "<b>닉네임</b>  <color=#a98a7e>(게임 안에서 쓰는 이름, 16자까지)</color>", krStyle);
            y += 28;
            GUI.enabled = !Account.Busy;
            nickInput = GUI.TextField(new Rect(x, y, w, 38), nickInput ?? "", 16, krField);
            GUI.enabled = true;
            y += 56;

            float bw = w, bh = 52f * k;
            if (Account.Busy)
            {
                LocGUI.Label(new Rect(x, y, w, 50), $"<color=#8fd8ff>{Account.Status}</color>", krSmall);
                y += 56;
                if (MenuButton(new Rect(x, y, bw, bh), "CANCEL", true)) Account.Cancel();
                return;
            }

            if (MenuButton(new Rect(x, y, bw, bh), "GOOGLE LOGIN", cfg.GoogleReady))
            {
                accountError = null;
                StartCoroutine(Account.GoogleSignIn((ok, err) =>
                {
                    if (!ok) { accountError = err; return; }
                    if (!string.IsNullOrWhiteSpace(nickInput)) Account.SetNickname(nickInput);
                    page = Page.Main;
                    Toast(CloudSave.LastMessage ?? $"{Account.DisplayName}님, 환영합니다!");
                }));
            }
            y += bh + 8;
            if (!cfg.GoogleReady)
            {
                LocGUI.Label(new Rect(x, y, w, 40), "<color=#d9a066>Google 로그인 준비 안 됨: Resources/DungeonDice/AccountConfig에 OAuth 클라이언트 ID·보안 비밀(데스크톱 앱)을 넣으세요.</color>", krSmall);
                y += 44;
            }
            else
            {
                LocGUI.Label(new Rect(x, y, w, 24), "<color=#a98a7e>브라우저가 열리면 Google 계정을 고르세요.</color>", krSmall);
                y += 28;
            }

            if (cfg.allowGuest)
            {
                y += 6;
                if (MenuButton(new Rect(x, y, bw, bh), "PLAY AS GUEST", true))
                {
                    if (string.IsNullOrWhiteSpace(nickInput)) accountError = "게스트로 시작하려면 닉네임을 입력하세요.";
                    else
                    {
                        Account.CreateGuest(nickInput);
                        page = Page.Main;
                        Toast($"{Account.DisplayName}님, 환영합니다!");
                    }
                }
                y += bh + 6;
                LocGUI.Label(new Rect(x, y, w, 40), "<color=#a98a7e>게스트 계정은 이 PC에만 저장됩니다. 나중에 '내 계정'에서 Google로 바꿀 수 있습니다.</color>", krSmall);
                y += 44;
            }
            if (!string.IsNullOrEmpty(accountError)) LocGUI.Label(new Rect(x, y, w, 44), $"<color=#ff7a6a>{accountError}</color>", krSmall);
        }

        // ── 이 기기와 클라우드의 진행이 다를 때 ────────────
        void DrawConflict(float x, float y, float w, float k)
        {
            var c = CloudSave.Pending;
            LocGUI.Label(new Rect(x, y, w, 44), "이 기기와 클라우드에 서로 다른 진행이 있습니다. 어느 쪽으로 계속할까요?", krSmall); y += 52;
            float bh = 52f * k;
            LocGUI.Label(new Rect(x, y, w, 24), "<b>클라우드</b>", krStyle); y += 26;
            LocGUI.Label(new Rect(x, y, w, 22), c.Cloud, krSmall); y += 26;
            if (MenuButton(new Rect(x, y, w, bh), "USE CLOUD", true)) { AudioManager.Sfx(Sounds.Click); CloudSave.Resolve(CloudSave.Choice.Cloud); }
            y += bh + 20;
            LocGUI.Label(new Rect(x, y, w, 24), "<b>이 기기</b>", krStyle); y += 26;
            LocGUI.Label(new Rect(x, y, w, 22), c.Local, krSmall); y += 26;
            if (MenuButton(new Rect(x, y, w, bh), "USE THIS DEVICE", true)) { AudioManager.Sfx(Sounds.Click); CloudSave.Resolve(CloudSave.Choice.Local); }
            y += bh + 20;
            if (MenuButton(new Rect(x, y, w, bh), "LATER", true)) { AudioManager.Sfx(Sounds.Click); CloudSave.Resolve(CloudSave.Choice.Later); }
            y += bh + 8;
            LocGUI.Label(new Rect(x, y, w, 44), "<color=#a98a7e>고르지 않은 쪽은 이 기기의 backup 폴더에 남습니다. 나중에 고르면 그때까지 클라우드 백업이 멈춥니다.</color>", krSmall);
        }

        bool accountDeleteAsk;   // 계정 삭제를 한 번 눌러 확인을 기다리는 중

        // ── 내 계정 ───────────────────────────────────────
        void DrawAccountPage(float x, float y, float w, float k)
        {
            var a = Account.Current;
            if (a == null) { page = Page.Login; return; }
            LocGUI.Label(new Rect(x, y, w, 26), $"<b>{Account.DisplayName}</b>  <color=#a98a7e>{a.ProviderName} 계정</color>", krStyle); y += 30;
            if (!a.IsGuest && !string.IsNullOrEmpty(a.email)) { LocGUI.Label(new Rect(x, y, w, 22), $"<color=#a98a7e>{a.email}</color>", krSmall); y += 24; }
            LocGUI.Label(new Rect(x, y, w, 22), $"<color=#a98a7e>만든 날 {a.createdAt} · 마지막 로그인 {a.lastLoginAt}</color>", krSmall); y += 34;

            LocGUI.Label(new Rect(x, y, w, 24), "<b>닉네임 바꾸기</b>", krStyle); y += 28;
            nickInput = GUI.TextField(new Rect(x, y, w - 90, 36), nickInput ?? "", 16, krField);
            var save = new Rect(x + w - 82, y, 82, 36);
            UiTex.Bevel(save, UiTex.Ember, UiTex.GoldHi);
            LocGUI.Label(save, "<color=#ffffff>저장</color>", new GUIStyle(krStyle) { alignment = TextAnchor.MiddleCenter });
            if (LocGUI.Button(save, GUIContent.none, GUIStyle.none)) { Account.SetNickname(nickInput); Toast("닉네임을 바꿨습니다"); }
            y += 52;

            float bw = w, bh = 48f * k;
            var cfg = AccountConfig.Current;
            if (a.IsGuest && cfg.GoogleReady)
            {
                if (Account.Busy)
                {
                    LocGUI.Label(new Rect(x, y, w, 40), $"<color=#8fd8ff>{Account.Status}</color>", krSmall); y += 44;
                    if (MenuButton(new Rect(x, y, bw, bh), "CANCEL", true)) Account.Cancel();
                    y += bh + 8;
                }
                else
                {
                    if (MenuButton(new Rect(x, y, bw, bh), "LINK GOOGLE", !CloudSave.Deleting))
                    {
                        string keep = Account.DisplayName;
                        StartCoroutine(Account.GoogleSignIn((ok, err) =>
                        {
                            accountError = ok ? null : err;
                            if (ok) { Account.SetNickname(keep); nickInput = keep; Toast(CloudSave.LastMessage ?? "Google 계정으로 바꿨습니다"); }
                        }));
                    }
                    y += bh + 8;
                }
            }
            if (MenuButton(new Rect(x, y, bw, bh), "LOGOUT", !Account.Busy && !CloudSave.Deleting))
            {
                Account.Logout();
                nickInput = "";
                page = Page.Login;
                Toast("로그아웃했습니다");
            }
            y += bh + 8;
            if (MenuButton(new Rect(x, y, bw, bh), CloudSave.Deleting ? "DELETING..." : accountDeleteAsk ? "DELETE FOREVER" : "DELETE ACCOUNT", !Account.Busy && !CloudSave.Deleting, danger: true))
            {
                AudioManager.Sfx(Sounds.Click);
                accountError = null;
                if (!accountDeleteAsk) accountDeleteAsk = true;
                else
                {
                    accountDeleteAsk = false;
                    StartCoroutine(CloudSave.DeleteAccount((ok, err) =>
                    {
                        accountError = err;
                        if (!Account.HasAccount) { nickInput = ""; page = Page.Login; }
                        if (ok) Toast("계정을 삭제했습니다");
                    }));
                }
            }
            y += bh + 8;
            if (accountDeleteAsk)
            {
                LocGUI.Label(new Rect(x, y, w, 44), "<color=#ff7a6a>서버의 백업과 이 기기의 저장 · 업적이 모두 지워지고 되돌릴 수 없습니다. 한 번 더 누르면 삭제합니다.</color>", krSmall);
                y += 46;
            }
            PrivacyLink(new Rect(x, y, w, 24));
            y += 30;
            if (!string.IsNullOrEmpty(accountError)) LocGUI.Label(new Rect(x, y, w, 44), $"<color=#ff7a6a>{accountError}</color>", krSmall);
        }

        // ── 업데이트 ──────────────────────────────────────
        void DrawUpdatePage(Rect r, float x, float y, float w, float k)
        {
            var m = Updater.Latest;
            var s = Updater.Current;
            LocGUI.Label(new Rect(x, y, w, 26), $"지금 버전 <b>{Updater.CurrentVersion}</b>" + (m != null ? $"  →  최신 <b>{m.version}</b>" : ""), krStyle); y += 30;
            if (Updater.Mandatory) { LocGUI.Label(new Rect(x, y, w, 40), "<color=#ff7a6a>이 버전으로는 더 플레이할 수 없습니다. 업데이트가 필요합니다.</color>", krSmall); y += 40; }
            if (m != null)
            {
                LocGUI.Label(new Rect(x, y, w, 22), $"<color=#a98a7e>{m.date} · {(m.size > 0 ? $"{m.size / 1048576f:0.0} MB" : "")}</color>", krSmall); y += 26;
                if (m.notes != null && m.notes.Length > 0)
                {
                    LocGUI.Label(new Rect(x, y, w, 24), "<b>바뀐 점</b>", krStyle); y += 26;
                    foreach (var n in m.notes)
                    {
                        if (y > r.yMax - 220) { LocGUI.Label(new Rect(x, y, w, 22), "…", krSmall); y += 22; break; }
                        LocGUI.Label(new Rect(x + 8, y, w - 8, 40), "• " + n, krSmall);
                        y += 22;
                    }
                }
            }
            y = Mathf.Max(y + 10, r.yMax - 210);
            float bw = w, bh = 48f * k;
            switch (s)
            {
                case Updater.State.Checking:
                    LocGUI.Label(new Rect(x, y, w, 30), "확인 중…", krStyle);
                    break;
                case Updater.State.UpToDate:
                case Updater.State.Idle:
                    LocGUI.Label(new Rect(x, y, w, 30), "최신 버전입니다.", krStyle); y += 36;
                    if (MenuButton(new Rect(x, y, bw, bh), "CHECK AGAIN", true)) StartCoroutine(Updater.Check());
                    break;
                case Updater.State.Disabled:
                    LocGUI.Label(new Rect(x, y, w, 44), "<color=#a98a7e>업데이트 주소가 없습니다 (Resources/DungeonDice/UpdateConfig의 manifestUrl).</color>", krSmall);
                    break;
                case Updater.State.Available:
                    if (MenuButton(new Rect(x, y, bw, bh), "DOWNLOAD", true)) StartCoroutine(Updater.Download());
                    break;
                case Updater.State.Downloading:
                {
                    var bar = new Rect(x, y, w, 22);
                    UiTex.Fill(bar, UiTex.Outline);
                    UiTex.Fill(new Rect(bar.x + 2, bar.y + 2, bar.width - 4, bar.height - 4), UiTex.SurfaceLow);
                    UiTex.Fill(new Rect(bar.x + 2, bar.y + 2, (bar.width - 4) * Updater.Progress, bar.height - 4), UiTex.Ember);
                    LocGUI.Label(bar, $"<color=#ffffff>{Mathf.RoundToInt(Updater.Progress * 100)}%</color>", new GUIStyle(krSmall) { alignment = TextAnchor.MiddleCenter });
                    y += 32;
                    if (MenuButton(new Rect(x, y, bw, bh), "CANCEL", true)) Updater.CancelDownload();
                    break;
                }
                case Updater.State.Ready:
                    LocGUI.Label(new Rect(x, y, w, 26), "받기 완료 — 설치하면 게임이 다시 시작됩니다.", krSmall); y += 28;
                    if (MenuButton(new Rect(x, y, bw, bh), "INSTALL", true))
                    {
                        var err = Updater.ApplyAndRestart();
                        if (err != null) Toast(err);
                    }
                    break;
                case Updater.State.Failed:
                    LocGUI.Label(new Rect(x, y, w, 44), $"<color=#ff7a6a>{Updater.Error}</color>", krSmall); y += 46;
                    if (MenuButton(new Rect(x, y, bw, bh), "RETRY", true)) StartCoroutine(Updater.Latest != null ? Updater.Download() : Updater.Check());
                    break;
            }
            if (Updater.Mandatory)
            {
                float qb = 220f * k;
                if (MenuButton(new Rect(r.center.x - qb / 2f, r.yMax - bh - 18, qb, bh), "QUIT", true)) Quit();
            }
        }
    }
}
