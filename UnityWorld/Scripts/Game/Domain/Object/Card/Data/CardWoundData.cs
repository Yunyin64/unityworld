using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>正式伤势卡的附属数据。体量和常驻资格始终以当前卡为准。</summary>
    public sealed class CardWoundData : IDomainDataBase
    {
        /// <summary>所属世界卡的实例号。</summary>
        public int CardId { get; init; }

        /// <summary>战外生效的常驻伤势格数。待腾位不改变体量。</summary>
        public int Size
        {
            get
            {
                var card = CardMgr.Instance.GetById(CardId);
                return card.IsResident && !card.IsTemp ? card.GetSize() : 0;
            }
        }

        /// <summary>复制伤势卡关联。</summary>
        public IDomainDataBase Clone() => (CardWoundData)MemberwiseClone();

        /// <summary>记录实例和每周伤损。</summary>
        public void Log() => LogMgr.Instance.Dbg("│  伤势卡 {0}，每周伤损 {1}", CardId, Size);
    }

    public partial class Card
    {
        /// <summary>仅正式伤势卡拥有此记录，局内副本与装配草稿不借用世界卡的数据。</summary>
        public CardWoundData? WoundData => IsWound && ReferenceEquals(CardMgr.Instance.GetById(Id), this)
            ? CardMgr.Instance.WoundSystem.GetData(Id) : null;
    }
}
