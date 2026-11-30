using UnityEngine;

namespace Wuxia
{
    public enum ReputationKind { Good, Evil, Neutral }

    public sealed partial class StoryProgress
    {
        public float xunCarryGoodFame;
    }

    public sealed partial class GameState
    {
        public int GoodFame { get; private set; }
        public int EvilFame { get; private set; }
        public int NeutralFame { get; private set; }

        public int Reputation
        {
            get => GoodFame + EvilFame + NeutralFame;
            // Existing scalar debits (including patronage) spend across the three axes.
            private set => AdjustGeneralFame(value - Reputation);
        }

        public string FameSpectrum => Spectrum(GoodFame, EvilFame);

        internal static string Spectrum(int good, int evil) =>
            good - evil >= 10 ? "偏善" : evil - good >= 10 ? "偏惡" :
            good >= 20 && evil >= 20 ? "不正不邪" : "中立";

        public void GainReputation(int amount, ReputationKind kind)
        {
            int change = ReputationEffect(amount);
            switch (kind)
            {
                case ReputationKind.Good: GoodFame = Mathf.Max(0, GoodFame + change); break;
                case ReputationKind.Evil: EvilFame = Mathf.Max(0, EvilFame + change); break;
                default: AdjustGeneralFame(change); break;
            }
        }

        private void AdjustGeneralFame(int change)
        {
            if (change >= 0)
            {
                NeutralFame += change;
                return;
            }

            int remaining = -change;
            int neutral = Mathf.Min(Mathf.Max(0, NeutralFame), remaining);
            NeutralFame -= neutral;
            remaining -= neutral;
            // Spend the aligned axes proportionately so a generic cost does not pick a side.
            int aligned = GoodFame + EvilFame;
            int spent = Mathf.Min(aligned, remaining);
            if (spent > 0)
            {
                int goodSpent = (int)((long)spent * GoodFame / aligned);
                GoodFame -= goodSpent;
                EvilFame -= spent - goodSpent;
            }
            NeutralFame -= remaining - spent;
        }

        internal static ReputationKind FameKind(string tag) => tag switch
        {
            "good" => ReputationKind.Good,
            "evil" => ReputationKind.Evil,
            _ => ReputationKind.Neutral
        };

        internal static string FameLabel(string tag) => FameKind(tag) switch
        {
            ReputationKind.Good => "善名",
            ReputationKind.Evil => "惡名",
            _ => "中立名氣"
        };
    }
}
