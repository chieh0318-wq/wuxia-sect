using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 S2C: every player-facing line of the 包圍網 (formation, waves, the three ways it ends, the invitation to join).
    /// Each method is called from GameState.V1129Siege / GameState.CallAid at the moment the event happens; the monthly
    /// report (江湖大事), the 山門軍情 desk, the envoy dialog or the battle result shows it.
    /// </summary>
    internal static class LeagueText
    {
        private static string List(IEnumerable<string> names) => string.Join("、", names);

        // v1129 T43: formed by 警戒 conquests (3 → first league; 7 → the top-tier sects may join).
        internal static string FormedAgainstPlayer(string leader, IEnumerable<string> members, int conquests, bool second) =>
            $"【包圍網】本門警戒期間連取 {conquests} 處據點，{leader}登高一呼，{List(members)}歃血為盟，誓要合力圍堵本門" +
            (second ? "——此番連威震天下的大派也已入盟。" : "。") +
            "盟約以一年為期；擊退聯軍三次，或盟中門派離散逾三分之一，包圍網便撐不下去。";

        internal static string FormedAgainstRealm(string leader, IEnumerable<string> members, string target, string why) =>
            $"【包圍網】{target}{why}，江湖人人自危。{leader}遍傳書信，{List(members)}共推{leader}為盟主，約定一年之內合力討之。";

        internal static string InviteNews(string leader, string target) =>
            $"【包圍網】{leader}遣使持帖上山，邀本門共討{target}。（可在「軍情」或「來使」答覆）";

        internal static string InviteSpeech(string leader, string target) =>
            $"{leader}的使者雙手奉上盟帖：「{target}兼併鄰里，此風不可長。貴派若肯共襄義舉，攻{target}山門之日，盟中各派必遣好手相助。」";

        internal static string Joined(string leader, string target, string members) =>
            $"你收下{leader}的盟帖，回書允諾：攻打{target}之日，本門必至。{members}聞訊，皆遣人致意。" +
            $"（攻{target}山門時，盟中各派各遣至多三名非掌門高手助陣）";

        internal static string Declined(string leader) =>
            $"你婉言謝絕{leader}的盟帖。使者面色一沉：「也罷，只盼貴派日後莫要後悔。」（{leader}態度 −5）";

        internal static string WaveAtPlayer(IEnumerable<string> senders, string commander, string goal, WarHelper[] helpers)
        {
            string line = $"【包圍網】{List(senders)}遣人聯手，由{commander}統領，直指{goal}。";
            if (helpers is not { Length: > 0 }) return line;
            var groups = helpers.GroupBy(h => h.faction)
                .Select(g => $"{GameState.FindFaction(g.Key)?.Label ?? g.Key}遣{string.Join("、", g.Select(h => h.name))}");
            return line + $"\n　各派來犯：{string.Join("；", groups)}。諸派掌門皆坐鎮本山，未曾親至。";
        }

        internal static string WaveAtRealm(IEnumerable<string> senders, string target) =>
            $"【包圍網】盟中{List(senders)}分路進逼{target}，烽煙四起。";

        internal static string TimeUp(string leader, string members, bool player, string target) => player
            ? $"【包圍網】盟約一年期滿。{members}各有門中事務待理，{leader}亦無力強留，聯軍拔營散去，圍堵本門之勢就此消解。"
            : $"【包圍網】盟約一年期滿，{members}各自回去料理門中事務，{target}之圍不了了之。";

        internal static string MemberLeft(string who, string why, int founders, int now) => why == "persuaded"
            ? $"【包圍網】{who}受人說動，悄然退出盟約（成軍時 {founders} 家，今餘 {now} 家）。餘眾仍在，圍勢未解。"
            : $"【包圍網】{who}山門失守，無力再戰（成軍時 {founders} 家，今餘 {now} 家）。餘眾仍在，圍勢未解。";

        internal static string DwindlePersuaded(string who, string rest, int founders, int now, bool player) =>
            $"【包圍網】{who}{(player ? "受本門說動" : "與對方暗通款曲")}，退出盟約。盟中只剩{rest}（成軍時 {founders} 家，今餘 {now} 家），" +
            "人心浮動，各派相繼撤兵，包圍網不攻自散。";

        internal static string DwindleFallen(string who, string rest, int founders, int now, bool player) =>
            $"【包圍網】{who}山門失守，無力再戰。{rest}眼見盟友折損（成軍時 {founders} 家，今餘 {now} 家），" +
            $"再無心戀戰，{(player ? "圍堵本門的" : "")}包圍網就此瓦解。";

        internal static string RepelledPlayer(string reason, string members, int fame) =>
            $"【包圍網瓦解】{reason}，{members}軍心大沮，一年之內士氣不振（攻山較易）。聲望 +{fame}。";

        internal static string RepelledAi(string reason, string members) =>
            $"【包圍網瓦解】{reason}，{members}軍心大沮，一年之內士氣不振。";

        internal static string TargetFell(string target) =>
            $"【包圍網】{target}根本之地已失，盟中各派分了地盤，各自收兵，包圍網功成而散。";
    }

    /// <summary>v1129 S2C: lines for asking a neighbour sect for fighters (山門軍情「號召援軍」 and the pre-攻山 invitation).</summary>
    internal static class AidText
    {
        internal static string Ask(string faction, string enemy, string place) =>
            $"你遣使持帖赴{faction}，陳說{enemy}來犯{place}之事，請其援手。";

        internal static string AskAssault(string faction, string foe, string place) =>
            $"你遣使赴{faction}，約其共攻{foe}所守的{place}。";

        internal static string AcceptLeader(string faction, string leader, string enemy) =>
            $"{leader}聽罷拍案而起：「唇亡齒寒，{enemy}今日犯你，明日便犯我，豈能袖手！」當即點了兩名門人，親自隨使者下山。";

        internal static string AcceptElder(string faction, string elder) =>
            $"{faction}議事半日，終由{elder}領著兩名門人啟程，帶話說：「掌門有令，此戰{faction}與貴派同進退。」";

        internal static string AcceptDisciples(string faction, int count) =>
            $"{faction}只派了 {count} 名門人前來，為首的拱手道：「師長們脫不開身，我等奉命聽候差遣。」";

        internal static string AcceptCowed(string faction, int count) =>
            $"{faction}懾於貴派聲勢，勉強撥出 {count} 名門人，來人神色拘謹，不敢多言。";

        internal static string AcceptLeague(string faction, WarHelper[] helpers) =>
            $"{faction}依江湖道義遣{string.Join("、", helpers.Select(h => h.name))}前來；掌門坐鎮本山，最得力的長老也留守未動。";

        internal static string RefuseBusy(string faction) =>
            $"{faction}回帖甚是客氣：「貴派之事本該援手，奈何門中正值多事之秋，抽不出人手，改日當面賠罪。」";

        internal static string RefuseCold(string faction) =>
            $"{faction}的知客連山門都沒讓使者進，只撂下一句：「與貴派素無深交，此事恕難從命。」";

        internal static string RefuseRival(string faction, string sect, string why) =>
            $"{faction}（{why}）冷笑道：「{sect}也有求人的一天？我派不落井下石，已是仁至義盡。」";

        internal static string TooFar(string faction, int days) =>
            $"{faction}雖與本門有約，然遠在 {days} 日路程之外，使者往返尚且不及，這一戰請不動。";

        internal static string GuestsFirst =>
            "來者人多勢眾，外來助陣的雜牌先行搶上，主攻一方的骨幹壓在後陣。";
    }
}
