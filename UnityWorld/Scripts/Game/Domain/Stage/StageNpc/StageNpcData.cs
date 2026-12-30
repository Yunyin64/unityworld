using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        // 对应 GlobalSetting.json 的 StageNpcFlags。按角色实际获得量累计，工作台用同一 ID 选取。
        internal const string GeneratedManaCountFlag = "GeneratedManaCount";
        internal const string TotalHuoGainedFlag = "TotalHuoGained";

        /// <summary>本角色本场运转的动态变量，随局内副本创建，战斗与闭关各自独立。</summary>
        public GlobalFlagBoard Flags { get; } = new();

        /// <summary>本场的灵盾值，与世界属性独立。</summary>
        public int ShieldValue { get; private set; }
        /// <summary>本场当前生命值</summary>
        private int Hp { get; set; }
        /// <summary>本场当前蓝条值</summary>
        private int Mp { get; set; }
        /// <summary>本场体量字段，占用量由场上卡求和</summary>
        private int Sp { get ; set; }

        // 持续轮数含当前轮。零对应本场持续。
        /// <summary>换算效果的最后有效轮次，零轮表示常驻</summary>
        internal int GetLastEffectRound(int rounds) => rounds == 0
            ? int.MaxValue
            : (int)Math.Min(int.MaxValue, (long)Backpack.Round + rounds - 1);

        /// <summary>读取当前生命值</summary>
        public int GetHp() => Hp;
        /// <summary>读取当前蓝条值</summary>
        public int GetMp() => Mp;
        /// <summary>汇总场上卡牌占用的体量</summary>
        public int GetSp() => Field.Sum(card => card.GetSize());

        /// <summary>调整额外灵盾。正值受灵盾获得量修正，盾值最低为零。</summary>
        public void ChangeShield(int val) => ChangeShield(val, null, null);

        /// <summary>应用获盾修正后调整护盾，并检查护盾耗尽</summary>
        internal void ChangeShield(int val, StageNpc source, StageCard sourceCard)
        {
            // 获盾修正只作用于仍能增加的盾值。扣盾和盾值已达上限时保留单次状态。
            if (val > 0 && ShieldValue < int.MaxValue)
            {
                var ctx = new APIContext { Caster = source, SourceCard = sourceCard, Scene = Scene, NpcTargets = [this] };
                val = ModifyAmount("ShieldGain", val, ctx);
            }

            int before = ShieldValue;
            ApplyShieldChange(val);
            Scene?.RecordChange(this, "Shield", before, ShieldValue);
            DispatchShieldExhausted(before, ShieldValue, "Effect", source, sourceCard);
        }

        /// <summary>变更护盾，限制在非负整数范围内并记录结果</summary>
        private void ApplyShieldChange(int val)
        {
            var before = ShieldValue;
            ShieldValue = (int)Math.Clamp((long)ShieldValue + val, 0, int.MaxValue);
            if (ShieldValue != before) Scene?.MarkPresentationEffect();
            Log($"护盾值变更：{val:+0.##;-0.##;0}，当前护盾={ShieldValue:0.##}");
        }

        /// <summary>护盾从正数降至零时派发耗尽事件</summary>
        private void DispatchShieldExhausted(int before, int after, string reason, StageNpc source, StageCard sourceCard)
        {
            if (before <= 0 || after != 0 || Scene == null) return;
            var ctx = new APIContext { Caster = this, SourceCard = sourceCard, Scene = Scene };
            ctx.Set("Reason", reason);
            ctx.Set("Before", before);
            ctx.Set("SourceNpc", source);
            Scene.TriggerEvent("OnShieldExhausted", ctx);
        }

        /// <summary>为指定元素添加护盾蓄积或降低其触发阈值</summary>
        internal void AddShieldCharge(string element, int threshold)
        {
            string id = $"ShieldCharge_{element}";
            var existing = GetAllModifiers().FirstOrDefault(modifier => modifier.DefineId == id);
            if (existing == null) AddModifier(id, threshold);
            else if (threshold < existing.CurrentStack)
            {
                existing.CurrentStack = threshold;
                Scene?.MarkPresentationEffect();
            }
        }

        /// <summary>用局内上限初始化生命和蓝条并记录开场体量</summary>
        public void InitData()
        {
            // 场上光环已生效，按本场上限初始化资源。
            Hp = GetHpMax();
            Mp = GetMpMax();
            Log($"NPC {GetName()}, HP={Hp}/{GetHpMax()}, MP={Mp}/{GetMpMax()}, SP={GetSp()}/{GetSpMax()}");
            Scene?.RecordLimits(this);
            Scene?.RecordEquipment(this);
        }

        // 命中由 DamageResolved 一次交付扣血与吸盾。治疗、归零恢复、截断独立交付。
        private void SetHP(int value, bool hit = false)
        {
            if (!hit) Scene?.RecordChange(this, nameof(Hp), Hp, value);
            Hp = value;
        }

        private void SetMP(int value)
        {
            Scene?.RecordChange(this, nameof(Mp), Mp, value);
            Mp = value;
        }

        // 上限提高不赠送资源。只有结算阶段截断溢出，界面读取不改变局内状态。
        internal void ClampResources()
        {
            int hpMax = GetHpMax();
            Scene?.RecordLimit(this, "HpMax", hpMax);
            SetHP(Math.Min(Hp, hpMax));
            int mpMax = GetMpMax();
            Scene?.RecordLimit(this, "MpMax", mpMax);
            SetMP(Math.Min(Mp, mpMax));
        }

        // ── 招式轮转 ──────────────────────────────────────────
        /// <summary>招式轮转当前指向的卡牌编号</summary>
        public int CurrentZhaoShiCardId { get; set; } = -1;
    }
}
