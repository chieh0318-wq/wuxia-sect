using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        private RectTransform prisonerDecoration;

        private RectTransform CreatePrisonerStage()
        {
            if (prisonerDecoration != null)
            {
                UnityEngine.Object.Destroy(prisonerDecoration.gameObject);
                prisonerDecoration = null;
            }
            prisonerDecoration = Rect("俘虜舞台", modalCard);
            Anchor(prisonerDecoration, Vector2.zero, Vector2.one, new(36, 92), new(-36, -108));
            prisonerDecoration.pivot = new Vector2(0, 1);
            return prisonerDecoration;
        }

        internal void ShowGatePrisonersModal(GameState state, GatePrisoner[] prisoners, Action<GatePrisoner> onPick, Action onClose)
        {
            ShowCreation("山門俘虜", Array.Empty<string>(), new[] { ("關閉", onClose) }, null);
            var stage = CreatePrisonerStage();
            float w = Mathf.Max(900f, modalCard.rect.width - 72f);
            float h = Mathf.Max(480f, modalCard.rect.height - 200f);

            string intro = prisoners.Length == 0
                ? "守門弟子拱手來報：「石室中眼下無人待審，四下安靜。」"
                : $"守門弟子移來一盞油燈，將戰後留在山中的名冊呈上（共 {prisoners.Length} 人待審）。點選名帖即可提審發落。";
            var banner = MapUi.Kit(stage, "提審序言", 0, 0, w, 54, "Wood", false);
            banner.GetComponent<Image>().raycastTarget = false;
            MapUi.Text(banner, intro, 18, 8, w - 36, 38, 19, MapUi.Paper, TextAnchor.MiddleLeft, "Narration");

            if (prisoners.Length == 0)
            {
                var emptyBox = MapUi.Kit(stage, "空室", 0, 72, w, h - 72, "Xuan", false);
                MapUi.Text(emptyBox, "石室空空，待下次征戰俘敵後方有人可審。", 40, (h - 72) * 0.4f, w - 80, 48, 22, MapUi.Ink, TextAnchor.MiddleCenter);
                return;
            }

            var viewport = MapUi.Rect(stage, "俘虜捲軸", 0, 68, w, h - 68);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            int cols = 2;
            float gap = 16f;
            float cardW = (w - gap * (cols - 1)) / cols;
            float cardH = 148f;
            int rows = (prisoners.Length + cols - 1) / cols;
            float contentH = Mathf.Max(h - 68, rows * (cardH + 12f));
            var content = MapUi.Rect(viewport, "名冊內容", 0, 0, w, contentH);
            scroll.viewport = viewport;
            scroll.content = content;

            for (int i = 0; i < prisoners.Length; i++)
            {
                var captive = prisoners[i];
                float cx = (i % cols) * (cardW + gap);
                float cy = (i / cols) * (cardH + 12f);
                var faction = GameState.FindFaction(captive.faction);
                var card = MapUi.Kit(content, captive.name, cx, cy, cardW, cardH, "Xuan", true);
                var click = card.gameObject.AddComponent<Button>();
                click.transition = Selectable.Transition.ColorTint;
                click.onClick.AddListener(() => { UiSfx.Play("page"); onPick(captive); });

                var tex = PortraitService.Resolve(captive.portrait, captive.gender);
                MapUi.Portrait(card, tex, 14, 14, 92, 120);

                var flag = MapUi.Panel(card, "勢力旗", cardW - 58, 0, 44, 56, faction?.Tint ?? new Color(.4f, .36f, .30f));
                flag.GetComponent<Image>().raycastTarget = false;
                string mark = string.IsNullOrEmpty(faction?.Label) ? "囚" : faction.Label.Substring(0, 1);
                MapUi.Text(flag, mark, 0, 4, 44, 46, 24, MapUi.Paper, TextAnchor.MiddleCenter, "Names");

                MapUi.Text(card, captive.name, 120, 12, cardW - 190, 34, 24, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
                var rankPill = MapUi.Panel(card, "品階", 120, 50, 56, 24, RankSystem.Color(captive.rank));
                rankPill.GetComponent<Image>().raycastTarget = false;
                MapUi.Text(rankPill, captive.rank ?? "B", 0, 0, 56, 24, 15, Color.white, TextAnchor.MiddleCenter, "Numbers");

                string status = captive.held ? "暫押石室" : "階前待審";
                MapUi.Text(card, $"{faction?.Label ?? captive.faction}・{status}", 184, 48, cardW - 200, 28, 17,
                    captive.held ? MapUi.Red : MapUi.Jade, TextAnchor.MiddleLeft);
                MapUi.Text(card, $"性格：{captive.personality}　{captive.gender}・{(captive.age > 0 ? captive.age : 36)} 歲",
                    120, 80, cardW - 136, 26, 17, MapUi.Ink);
                MapUi.Text(card, $"勸誘勝算約 {state.PersuadePrisonerChance(captive, false):P0}　｜　點擊提審發落 ›",
                    120, 110, cardW - 136, 26, 16, MapUi.Red);
            }
        }

        internal void ShowGatePrisonerModal(GameState state, GatePrisoner p, (string label, Action run)[] actions, string outcomeLine = null)
        {
            ShowCreation($"提審・{p.name}", Array.Empty<string>(), actions, null);
            var stage = CreatePrisonerStage();
            float w = Mathf.Max(900f, modalCard.rect.width - 72f);
            float h = Mathf.Max(480f, modalCard.rect.height - 200f);

            var faction = GameState.FindFaction(p.faction);
            float leftW = Mathf.Min(420f, w * 0.34f);
            float rightX = leftW + 20f;
            float rightW = w - rightX;

            var dossier = MapUi.Kit(stage, "囚者卷宗", 0, 0, leftW, h, "Wood", false);
            var tex = PortraitService.Resolve(p.portrait, p.gender);
            MapUi.Portrait(dossier, tex, 20, 20, 164, 214);

            var flag = MapUi.Panel(dossier, "勢力旗", leftW - 68, 0, 50, 68, faction?.Tint ?? new Color(.4f, .36f, .30f));
            flag.GetComponent<Image>().raycastTarget = false;
            string mark = string.IsNullOrEmpty(faction?.Label) ? "囚" : faction.Label.Substring(0, 1);
            MapUi.Text(flag, mark, 0, 6, 50, 52, 28, MapUi.Paper, TextAnchor.MiddleCenter, "Names");

            MapUi.Text(dossier, p.name, 198, 22, leftW - 216, 42, 26, MapUi.Gold, TextAnchor.MiddleLeft, "Names");
            MapUi.Text(dossier, faction?.Label ?? p.faction, 198, 66, leftW - 216, 28, 18, MapUi.Paper);
            var rankBadge = MapUi.Panel(dossier, "武階", 198, 102, 74, 28, RankSystem.Color(p.rank));
            rankBadge.GetComponent<Image>().raycastTarget = false;
            MapUi.Text(rankBadge, $"武階 {p.rank}", 0, 0, 74, 28, 15, Color.white, TextAnchor.MiddleCenter);

            string statusText = p.disposition switch
            {
                "joined" => "已歸順本門",
                "released" => "已解縛放行",
                "dead" => "已伏誅",
                _ => p.held ? "暫押石室" : "階前待審"
            };
            MapUi.Text(dossier, $"狀態：{statusText}", 198, 140, leftW - 216, 26, 17, MapUi.Gold);
            MapUi.Text(dossier, $"性格：{p.personality}", 198, 170, leftW - 216, 26, 17, MapUi.Paper);
            MapUi.Text(dossier, $"{p.gender}・{(p.age > 0 ? p.age : 36)} 歲", 198, 200, leftW - 216, 26, 17, MapUi.Paper);

            MapUi.Panel(dossier, "分隔線", 20, 250, leftW - 40, 2, new Color(.72f, .58f, .36f, .55f));
            var fighter = faction != null ? state.FactionFighter(faction, p.name) : null;
            var bestLine = fighter?.lines != null ? RankSystem.BestCombat(fighter.lines) : null;
            string lineName = bestLine != null && MapSkillLine.Combat.TryGetValue(bestLine.id, out var ln) ? ln : "實戰";
            string martialNote = bestLine != null
                ? $"主修路數：{lineName}（{bestLine.rank}／{bestLine.cap}）"
                : $"戰陣品階：{p.rank}";
            MapUi.Text(dossier, martialNote, 20, 264, leftW - 40, 32, 18, MapUi.Gold);

            string note = p.personality switch
            {
                "剛烈" => "性情剛烈，寧折不彎，勸誘難度較高（−7%）。",
                "審勢" => "審時度勢，見利可說動，勸誘勝算較高（+7%）。",
                _ => "性情沉著，不輕易許諾。"
            };
            MapUi.Text(dossier, note, 20, 304, leftW - 40, 70, 17, MapUi.Paper, TextAnchor.UpperLeft, "Narration");

            if (p.Available)
            {
                float c0 = state.PersuadePrisonerChance(p, false);
                float c1 = state.PersuadePrisonerChance(p, true);
                MapUi.Text(dossier, $"直接勸誘：{c0:P0}　｜　贈銀 {GameState.PrisonerGift} 再勸：{c1:P0}",
                    20, h - 60, leftW - 40, 40, 16, MapUi.Gold, TextAnchor.LowerLeft);
            }

            // Right side: scene description, captive speech, and custody notes.
            var sceneBox = MapUi.Kit(stage, "提審實景", rightX, 0, rightW, 180, "Xuan", false);
            string sceneText = outcomeLine ?? (p.held
                ? "石室中燈火微明，牆角鐵鍊微響。門人推開木柵，囚者抬頭望來，默候發落。"
                : "階前山風未止。來人衣上血跡已乾，雖被反縛雙手，仍站得筆直。");
            MapUi.Text(sceneBox, "【山門提審】", 22, 16, rightW - 44, 30, 20, MapUi.Red);
            MapUi.Text(sceneBox, sceneText, 22, 54, rightW - 44, 110, 21, MapUi.Ink, TextAnchor.UpperLeft, "Narration");

            var quoteBox = MapUi.Kit(stage, "囚者言語", rightX, 196, rightW, 150, "Xuan", false);
            string quote = outcomeLine != null
                ? "階前諸弟子靜候掌門號令。"
                : p.personality switch
                {
                    "剛烈" => $"「{p.name}落入爾手，要殺要剮悉聽尊便，休想叫我折節！」",
                    "審勢" => $"「勝敗乃江湖常事。掌門若有意相容，不妨開個明白價碼。」",
                    _ => p.held
                        ? "「階下之人，無話可多說。且看掌門如何處置。」"
                        : "「技不如人，無可推諉。貴派既拿了人，想來也有自己的章法。」"
                };
            MapUi.Text(quoteBox, $"【{p.name}】", 22, 16, rightW - 44, 30, 19, MapUi.Red);
            MapUi.Text(quoteBox, quote, 22, 52, rightW - 44, 84, 20, MapUi.Ink, TextAnchor.UpperLeft, "Narration");

            var tipsBox = MapUi.Kit(stage, "發落須知", rightX, 362, rightW, h - 362, "Wood", false);
            MapUi.Text(tipsBox,
                "・勸誘入夥：每旬至多勸說一次；若對方出身名門正派，心志尤堅。\n" +
                "・暫押石室：可防其脫逃，但囚禁會使對方略生怨懟（勸誘 −8%），收押後方可下令處斬。\n" +
                "・降卒初歸：初期忠誠偏低，出戰偶有拒戰之虞，須以時日與恩義撫慰。",
                22, 16, rightW - 44, h - 390, 17, MapUi.Paper, TextAnchor.UpperLeft, "Narration");
        }
    }
}
