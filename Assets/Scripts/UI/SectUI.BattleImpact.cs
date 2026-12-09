using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        // Presentation runs on an unscaled clock. Holding the contact frame locally
        // leaves Unity's time scale, menu transitions and capture timing intact.
        private IEnumerator PlayImpact(RectTransform stage, BattleUnitView attacker, BattleUnitView target,
            BattleEvent entry, int speed, bool firstBigMove, Action<BattleEvent> capture, Action onContact)
        {
            var spawned = new List<GameObject>();
            var afterimages = new List<(RawImage img, Color baseCol, float life, float maxLife)>();

            bool heavy = entry.Skill?.telegraph == true || entry.Skill?.all == true;
            bool guarded = entry.Target.statuses.ContainsKey("guard");
            var (elementSheet, tint) = entry.Skill?.element switch
            {
                "金" => ("metal", new Color(1f, .89f, .49f)),
                "木" => ("wood", new Color(.61f, 1f, .64f)),
                "水" => ("water", new Color(.57f, .83f, 1f)),
                "火" => ("fire", new Color(1f, .63f, .49f)),
                "土" => ("ground_crack", new Color(.93f, .72f, .45f)),
                _ => ("impact_cross", Color.white)
            };
            string category = ResolveSkillCategory(entry);
            string arc = ImpactArc(entry.Skill, category, heavy);
            var (swingCue, hitCue) = ImpactCues(category, guarded);

            Vector2 attackerBase = attacker.StandingPosition;
            Vector2 targetBase = target.StandingPosition;
            float stageH = stage.rect.height;
            Vector2 attackerMid = attackerBase + Vector2.up * (stageH * attacker.Root.anchorMin.y + 116f);
            Vector2 targetMid = targetBase + Vector2.up * (stageH * target.Root.anchorMin.y + 116f);

            var stagePosition = stage.anchoredPosition;
            var stageScale = stage.localScale;
            var attackerColor = attacker.Art.color;
            var targetColor = target.Art.color;
            var targetRect = target.Art.rectTransform;
            bool falls = !entry.Target.Alive;
            float tempo = Mathf.Sqrt(Mathf.Max(1, speed));
            float direction = entry.Actor.isPlayer ? 1f : -1f;

            void CleanupAll()
            {
                foreach (var go in spawned)
                    if (go != null) UnityEngine.Object.Destroy(go);
                spawned.Clear();
            }

            RawImage SpawnSprite(string id, Vector2 pos, float size, Color color, float angleDeg = 0f, bool stretchX = false, float widthOverride = 0f)
            {
                var texture = Resources.Load<Texture2D>("Battle/SkillFX/" + id);
                if (texture == null || stage == null) return null;
                var rect = Rect(id, stage);
                spawned.Add(rect.gameObject);
                var bottom = new Vector2(.5f, 0);
                float hw = (widthOverride > 0 ? widthOverride : size) * 0.5f;
                float hh = size * 0.5f;
                Anchor(rect, bottom, bottom, pos - new Vector2(hw, hh), pos + new Vector2(hw, hh));
                if (Mathf.Abs(angleDeg) > 0.1f)
                    rect.localRotation = Quaternion.Euler(0, 0, angleDeg);
                var image = AddImage(rect, texture);
                image.raycastTarget = false;
                image.color = color;
                SetFrame(image, 0, false);
                return image;
            }

            void SpawnAfterimage(Color ghostTint, float maxLife = .18f)
            {
                if (stage == null || attacker?.Art == null || attacker.Art.texture == null) return;
                var rect = Rect("Afterimage", stage);
                spawned.Add(rect.gameObject);
                rect.anchorMin = attacker.Root.anchorMin;
                rect.anchorMax = attacker.Root.anchorMax;
                rect.pivot = attacker.Root.pivot;
                rect.sizeDelta = attacker.Root.sizeDelta;
                rect.anchoredPosition = attacker.Root.anchoredPosition;
                rect.localScale = attacker.Root.localScale;
                var img = rect.gameObject.AddComponent<RawImage>();
                img.texture = attacker.Art.texture;
                img.uvRect = attacker.Art.uvRect;
                img.color = ghostTint;
                img.raycastTarget = false;
                rect.SetAsFirstSibling();
                afterimages.Add((img, ghostTint, maxLife, maxLife));
            }

            void TickAfterimages(float dt)
            {
                for (int i = afterimages.Count - 1; i >= 0; i--)
                {
                    var item = afterimages[i];
                    if (item.img == null) { afterimages.RemoveAt(i); continue; }
                    float nextLife = item.life - dt;
                    if (nextLife <= 0f)
                    {
                        UnityEngine.Object.Destroy(item.img.gameObject);
                        afterimages.RemoveAt(i);
                    }
                    else
                    {
                        var c = item.baseCol;
                        c.a = item.baseCol.a * (nextLife / item.maxLife);
                        item.img.color = c;
                        afterimages[i] = (item.img, item.baseCol, nextLife, item.maxLife);
                    }
                }
            }

            // Heavy / Ultimate skill name callout banner
            GameObject bannerObj = null;
            if ((heavy || firstBigMove) && entry.Skill != null)
            {
                var bannerTex = Resources.Load<Texture2D>("Battle/SkillFX/name_banner");
                if (bannerTex != null)
                {
                    var bRect = Rect("SkillBanner", stage);
                    spawned.Add(bRect.gameObject);
                    bannerObj = bRect.gameObject;
                    Anchor(bRect, new(.5f, 1f), new(.5f, 1f), new(-210, -76), new(210, -18));
                    var bImg = AddImage(bRect, bannerTex);
                    bImg.raycastTarget = false;
                    bImg.color = new Color(1f, 1f, 1f, .92f);
                    var bTxt = Label(bRect, entry.Skill.label ?? "", 22, TextAnchor.MiddleCenter);
                    bTxt.color = UiKit.HeaderGold;
                    bTxt.font = UiKit.Font("Titles", font);
                    Fill(bTxt.rectTransform, 6);
                }
            }

            // ── Phase 1: 起手蓄勢 (Windup) ──
            float windupDur = (heavy ? .16f : .11f) / tempo;
            RawImage windupFx = category switch
            {
                "sword" => SpawnSprite("arc_thin", attackerMid + Vector2.right * (direction * 14f), 110f, new Color(.78f, .95f, 1f, .9f), direction > 0 ? 35f : 145f),
                "blade" => SpawnSprite("arc_heavy", attackerMid + Vector2.up * 26f, 130f, new Color(1f, .74f, .42f, .9f), direction > 0 ? 55f : 125f),
                "music" => SpawnSprite("shock_ring", attackerMid, 160f, new Color(.50f, .96f, .86f, .85f)),
                "neigong" => SpawnSprite("shock_ring", attackerMid, 220f, new Color(tint.r, tint.g, tint.b, .85f)),
                "fist" => SpawnSprite("smoke", attackerBase + Vector2.up * 24f, 110f, new Color(.95f, .86f, .70f, .8f)),
                "polearm" => SpawnSprite("impact_cross", attackerMid + Vector2.right * (direction * 28f), 96f, new Color(1f, .94f, .68f, .9f)),
                "hidden" => SpawnSprite("smoke", attackerMid, 95f, new Color(.76f, .86f, .92f, .75f)),
                _ => null
            };
            for (float t = 0; t < windupDur && stage != null; )
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
                t += dt;
                float p = Mathf.Clamp01(t / windupDur);
                switch (category)
                {
                    case "sword":
                        attacker.Root.anchoredPosition = attackerBase + Vector2.left * (direction * 22f * p);
                        break;
                    case "blade":
                        attacker.Root.anchoredPosition = attackerBase + new Vector2(-direction * 20f * p, 24f * p);
                        break;
                    case "music":
                        if (windupFx != null) windupFx.rectTransform.localScale = Vector3.one * Mathf.Lerp(.6f, 1.35f, p);
                        break;
                    case "neigong":
                        if (windupFx != null) windupFx.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.25f, .45f, p);
                        attacker.Art.color = Color.Lerp(attackerColor, tint, p * .55f);
                        break;
                    case "fist":
                        attacker.Root.anchoredPosition = attackerBase + new Vector2(-direction * 14f * p, -12f * p);
                        break;
                    case "polearm":
                        attacker.Root.anchoredPosition = attackerBase + Vector2.left * (direction * 32f * p);
                        break;
                    case "hidden":
                        attacker.Root.anchoredPosition = attackerBase + new Vector2(-direction * 24f * p, 10f * p);
                        break;
                    case "qinggong":
                        var qc = attackerColor; qc.a = Mathf.Lerp(1f, .48f, p);
                        attacker.Art.color = qc;
                        break;
                }
                if (windupFx != null) SetFrame(windupFx, p, direction < 0);
                TickAfterimages(dt);
                yield return null;
            }
            if (windupFx != null) UnityEngine.Object.Destroy(windupFx.gameObject);
            if (stage == null) { CleanupAll(); yield break; }

            // ── Phase 2: 招式過程 (Travel / Projectile / Sonic Wave) ──
            AudioManager.Play(swingCue);
            float travelDur = (heavy ? .24f : .19f) / tempo;
            bool isRanged = category is "music" or "neigong" or "hidden";
            float stopDist = category switch
            {
                "polearm" => 175f,
                "qinggong" => 96f,
                "fist" => 102f,
                _ => 116f
            };
            Vector2 dashEnd = targetBase - Vector2.right * (direction * stopDist);

            // Ranged traveling FX setup
            var projList = new List<(RawImage img, Vector2 start, Vector2 end, float arcH, float delay, float startSize, float endSize)>();
            RawImage spearBeam = null;
            if (category == "music")
            {
                Color mCol = new(.48f, .96f, .86f, .95f);
                for (int i = 0; i < 3; i++)
                {
                    var wave = SpawnSprite(AvailableImpactSheet("music_wave", "water"), attackerMid, 105f, mCol);
                    projList.Add((wave, attackerMid + Vector2.up * (i == 1 ? 14f : -10f), targetMid, (i - 1) * 18f, i * .16f, 105f, 220f));
                }
            }
            else if (category == "neigong")
            {
                Color qCol = Color.Lerp(tint, new Color(.65f, .92f, 1f), .35f);
                var orb = SpawnSprite("palm", attackerMid, 125f, qCol);
                var ring = SpawnSprite("shock_ring", attackerMid, 145f, new Color(1f, .92f, .62f, .85f));
                projList.Add((orb, attackerMid, targetMid, 0f, 0f, 125f, 195f));
                projList.Add((ring, attackerMid, targetMid, 0f, .08f, 145f, 240f));
            }
            else if (category == "hidden")
            {
                float baseAng = Mathf.Atan2(targetMid.y - attackerMid.y, targetMid.x - attackerMid.x) * Mathf.Rad2Deg;
                for (int i = 0; i < 3; i++)
                {
                    var dart = SpawnSprite("projectile_trail", attackerMid, 92f, new Color(.85f, .95f, 1f, .95f), baseAng + (i - 1) * 8f);
                    projList.Add((dart, attackerMid, targetMid, (i - 1) * 26f, i * .14f, 92f, 110f));
                }
            }
            else if (category == "polearm")
            {
                Vector2 diff = targetMid - attackerMid;
                float dist = Mathf.Max(120f, diff.magnitude);
                float ang = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                spearBeam = SpawnSprite("spear_beam", (attackerMid + targetMid) * 0.5f, 110f, new Color(1f, .92f, .62f, .92f), ang, true, dist);
            }

            float nextGhostAt = 0f;
            Vector2 startPos = attacker.Root.anchoredPosition;
            for (float t = 0; t < travelDur && stage != null; )
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
                t += dt;
                float p = Mathf.Clamp01(t / travelDur);
                if (!isRanged)
                {
                    float ease = 1f - (1f - p) * (1f - p);
                    Vector2 pos = Vector2.Lerp(startPos, dashEnd, ease);
                    if (category == "blade")
                        pos.y += Mathf.Sin(Mathf.PI * p) * 76f;
                    else if (category == "qinggong")
                        pos.y += Mathf.Sin(Mathf.PI * 2f * p) * 54f;
                    attacker.Root.anchoredPosition = pos;

                    if (category is "sword" or "blade" or "qinggong" && p >= nextGhostAt)
                    {
                        Color gCol = category == "sword" ? new Color(.70f, .92f, 1f, .52f)
                            : category == "blade" ? new Color(1f, .64f, .44f, .48f)
                            : new Color(.55f, .95f, .88f, .58f);
                        SpawnAfterimage(gCol, .16f / tempo);
                        nextGhostAt += category == "qinggong" ? .22f : .30f;
                    }
                    if (spearBeam != null) SetFrame(spearBeam, p, false);
                }
                else
                {
                    attacker.Root.anchoredPosition = Vector2.Lerp(startPos, attackerBase + Vector2.right * (direction * 18f), p);
                    foreach (var pr in projList)
                    {
                        if (pr.img == null) continue;
                        float localP = Mathf.Clamp01((p - pr.delay) / Mathf.Max(.2f, 1f - pr.delay));
                        pr.img.gameObject.SetActive(p >= pr.delay);
                        if (p >= pr.delay)
                        {
                            Vector2 pos = Vector2.Lerp(pr.start, pr.end, localP);
                            pos.y += Mathf.Sin(Mathf.PI * localP) * pr.arcH;
                            var rt = pr.img.rectTransform;
                            float curSize = Mathf.Lerp(pr.startSize, pr.endSize, localP);
                            float half = curSize * 0.5f;
                            Anchor(rt, new(.5f, 0), new(.5f, 0), pos - new Vector2(half, half), pos + new Vector2(half, half));
                            SetFrame(pr.img, localP, direction < 0);
                        }
                    }
                }
                TickAfterimages(dt);
                yield return null;
            }
            if (spearBeam != null) UnityEngine.Object.Destroy(spearBeam.gameObject);
            foreach (var pr in projList)
                if (pr.img != null) UnityEngine.Object.Destroy(pr.img.gameObject);
            if (bannerObj != null) UnityEngine.Object.Destroy(bannerObj);
            if (stage == null) { CleanupAll(); yield break; }

            // ── Phase 3: 命中爆發與收勢回位 (Impact & Return) ──
            AudioManager.Play(hitCue);
            onContact();

            var impactFx = new List<RawImage>();
            void AddImp(string id, Vector2 pos, float size, Color col, float ang = 0f)
            {
                var fx = SpawnSprite(id, pos, size, col, ang);
                if (fx != null) impactFx.Add(fx);
            }
            switch (category)
            {
                case "sword":
                    AddImp(arc, targetMid, heavy ? 340 : 265, Color.white, direction > 0 ? 26f : -26f);
                    AddImp(arc, targetMid, heavy ? 320 : 245, new Color(.78f, .96f, 1f), direction > 0 ? -28f : 28f);
                    AddImp("ink_trail", targetMid, 250, Color.white);
                    break;
                case "blade":
                    AddImp(arc, targetMid, heavy ? 375 : 295, Color.white);
                    AddImp("ground_crack", targetBase + Vector2.up * 26f, heavy ? 280 : 210, new Color(.95f, .80f, .58f));
                    AddImp("debris", targetBase + Vector2.up * 44f, 230, Color.white);
                    break;
                case "music":
                    AddImp(AvailableImpactSheet("music_wave", "water"), targetMid, heavy ? 340 : 260, new Color(.52f, .96f, .88f));
                    AddImp("shock_ring", targetMid, heavy ? 360 : 270, new Color(.72f, 1f, .92f));
                    break;
                case "neigong":
                    AddImp("palm", targetMid, heavy ? 330 : 255, tint);
                    AddImp("shock_ring", targetMid, heavy ? 380 : 280, Color.white);
                    AddImp(elementSheet, targetMid, heavy ? 300 : 215, tint);
                    break;
                case "fist":
                    AddImp("palm", targetMid, heavy ? 310 : 240, Color.white);
                    AddImp("impact_cross", targetMid, 240, new Color(1f, .86f, .54f));
                    AddImp("shock_ring", targetMid, 260, Color.white);
                    break;
                case "polearm":
                    AddImp("spear_beam", targetMid, heavy ? 340 : 265, new Color(1f, .92f, .65f));
                    AddImp("impact_cross", targetMid, 250, Color.white);
                    break;
                case "hidden":
                    AddImp("impact_cross", targetMid, 220, new Color(.85f, .96f, 1f));
                    AddImp(AvailableImpactSheet("poison", elementSheet), targetMid, 235, tint);
                    break;
                case "qinggong":
                    AddImp("arc_thin", targetMid, 270, new Color(.72f, .98f, 1f));
                    AddImp(AvailableImpactSheet("lightning", "ink_trail"), targetMid, 245, Color.white);
                    break;
                default:
                    AddImp(arc, targetMid, heavy ? 340 : 260, Color.white);
                    AddImp(elementSheet, targetMid, heavy ? 290 : 205, tint);
                    break;
            }

            float hold = (heavy ? .075f : .050f) / tempo;
            float duration = (firstBigMove ? .48f : heavy ? .34f : .28f) / tempo;
            Vector2 returnFrom = attacker.Root.anchoredPosition;
            for (float time = 0; time < duration && stage != null; )
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
                time += dt;
                float progress = Mathf.Clamp01((time - hold) / Mathf.Max(.04f, duration - hold));
                float shakeAmp = category == "blade" ? (heavy ? 18f : 12f) : (heavy ? 15f : 8f);
                float shake = time < hold ? 0 : Mathf.Sin(progress * 36f) * (1f - progress) * shakeAmp;
                stage.anchoredPosition = stagePosition + new Vector2(shake, shake * .27f);
                if (firstBigMove) stage.localScale = stageScale * (1f + .037f * (1f - progress));

                var illumination = Color.Lerp(tint, targetColor, progress);
                if (falls)
                {
                    illumination.a *= Mathf.Lerp(1f, .25f, progress);
                    targetRect.localRotation = Quaternion.Euler(0, 0, direction * -24f * progress);
                }
                target.Art.color = illumination;

                if (progress > .38f)
                {
                    float retP = Mathf.Clamp01((progress - .38f) / .62f);
                    attacker.Root.anchoredPosition = Vector2.Lerp(returnFrom, attackerBase, retP);
                    attacker.Art.color = Color.Lerp(attacker.Art.color, attackerColor, retP);
                }
                foreach (var fx in impactFx)
                    SetFrame(fx, progress, direction < 0);

                if (progress >= .36f && capture != null)
                {
                    capture(entry);
                    capture = null;
                }
                TickAfterimages(dt);
                yield return null;
            }

            if (stage == null) { CleanupAll(); yield break; }
            stage.anchoredPosition = stagePosition;
            stage.localScale = stageScale;
            attacker.Root.anchoredPosition = attackerBase;
            attacker.Art.color = attackerColor;
            if (falls)
            {
                targetColor.a = .25f;
                targetRect.localRotation = Quaternion.Euler(0, 0, direction * -24f);
            }
            target.Art.color = targetColor;
            CleanupAll();
        }

        private static string ResolveSkillCategory(BattleEvent entry)
        {
            var skill = entry.Skill;
            if (skill != null && !string.IsNullOrEmpty(skill.category))
                return skill.category;
            if (skill?.id?.StartsWith("sm_", StringComparison.Ordinal) == true)
            {
                var parts = skill.id.Split('_');
                if (parts.Length >= 4) return parts[parts.Length - 2];
            }
            if (skill != null)
            {
                var art = MartialArts.All.FirstOrDefault(a =>
                    (!string.IsNullOrEmpty(a.move) && a.move == skill.id) ||
                    (!string.IsNullOrEmpty(a.name) && a.name == skill.label));
                if (art != null && !string.IsNullOrEmpty(art.category))
                    return art.category;
            }
            if (entry.Actor?.isInstrument == true) return "music";
            if (skill?.inner == true || skill?.id == "seal") return "neigong";
            if (!string.IsNullOrEmpty(entry.Actor?.weaponKind)) return entry.Actor.weaponKind;
            string lbl = skill?.label ?? "";
            if (lbl.Contains("劍")) return "sword";
            if (lbl.Contains("刀")) return "blade";
            if (lbl.Contains("琴") || lbl.Contains("音") || lbl.Contains("曲") || lbl.Contains("笛") || lbl.Contains("簫")) return "music";
            if (lbl.Contains("槍") || lbl.Contains("棍") || lbl.Contains("槊") || lbl.Contains("戟")) return "polearm";
            if (lbl.Contains("鏢") || lbl.Contains("針") || lbl.Contains("毒") || lbl.Contains("暗")) return "hidden";
            if (lbl.Contains("步") || lbl.Contains("蹤") || lbl.Contains("閃") || lbl.Contains("影") || lbl.Contains("輕")) return "qinggong";
            if (lbl.Contains("功") || lbl.Contains("氣") || lbl.Contains("訣") || lbl.Contains("心")) return "neigong";
            return "fist";
        }

        private static string ImpactArc(BattleSkill skill, string category, bool heavy)
        {
            return category switch
            {
                "blade" => AvailableImpactSheet("blade_slash", "arc_medium"),
                "sword" => AvailableImpactSheet("sword_thrust", "arc_thin"),
                "polearm" => "spear_beam",
                "hidden" => "projectile_trail",
                "fist" => "palm",
                "music" => AvailableImpactSheet("music_wave", "water"),
                "neigong" => "palm",
                "qinggong" => "arc_thin",
                _ => skill?.id switch
                {
                    "seal" => "palm",
                    "attack" => "arc_thin",
                    _ => heavy ? "arc_heavy" : "arc_medium"
                }
            };
        }

        private static string AvailableImpactSheet(string sheet, string fallback) =>
            Resources.Load<Texture2D>("Battle/SkillFX/" + sheet) != null ? sheet : fallback;

        private static (string swing, string hit) ImpactCues(string category, bool guarded)
        {
            var (swing, hit) = category switch
            {
                "blade" or "polearm" => ("swing_blade", "hit_blade"),
                "sword" or "hidden" or "qinggong" => ("swing_sword", "hit_sword"),
                "music" => ("pluck_qin", "hit_qin"),
                _ => ((string)null, (string)null)
            };
            return (AvailableImpactCue(swing, "swing_fist"),
                guarded ? "hit_guard" : AvailableImpactCue(hit, "hit_fist"));
        }

        private static string AvailableImpactCue(string cue, string fallback) =>
            cue != null && Resources.Load<AudioClip>("Audio/Sfx/" + cue) != null ? cue : fallback;

        private static bool UsesRecoveryEffect(BattleEvent entry) =>
            entry.Recovery && (entry.Skill?.heal > 0 || (entry.Skill == null && entry.Actor == null));

        private IEnumerator PlayRecovery(BattleUnitView unit)
        {
            var texture = Resources.Load<Texture2D>("Battle/SkillFX/heal_lotus");
            if (texture == null) yield break;
            var rect = Rect("Recovery", unit.Root);
            var center = new Vector2(.5f, .45f);
            Anchor(rect, center, center, new(-112, -112), new(112, 112));
            var art = AddImage(rect, texture);
            art.raycastTarget = false;
            for (float elapsed = 0; elapsed < .34f && art != null; elapsed += Time.unscaledDeltaTime)
            {
                SetFrame(art, elapsed / .34f, false);
                yield return null;
            }
            if (art != null) UnityEngine.Object.Destroy(art.gameObject);
        }

        private static void SetFrame(RawImage strip, float progress, bool flip)
        {
            if (strip == null) return;
            const int frames = 6;
            int frame = Mathf.Min(frames - 1, (int)(progress * frames));
            float width = 1f / frames;
            strip.uvRect = new Rect((frame + (flip ? 1 : 0)) * width, 0, flip ? -width : width, 1);
        }
    }
}
