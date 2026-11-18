using GameCreator.Runtime.Common;
using GameCreator.Runtime.Inventory;

namespace DemonIncursion.Raid
{
    /// <summary>
    /// A copy of everything in a Bag (shape, items with their properties such as durability,
    /// wealth, equipment, cooldowns) that can be put into another Bag later, e.g. the player's
    /// bag in the raid scene after leaving the hub. Uses Game Creator's own save tokens.
    /// </summary>
    public class BagSnapshot
    {
        private readonly TokenBag m_Token;

        private BagSnapshot(TokenBag token)
        {
            this.m_Token = token;
        }

        public static BagSnapshot Capture(Bag bag)
        {
            if (bag == null) return null;
            return new BagSnapshot(new TokenBag(bag, true, true, true, true, true));
        }

        public void Restore(Bag bag)
        {
            if (bag == null || this.m_Token == null) return;

            bag.Shape.OnLoad(this.m_Token.Shape);
            bag.Content.OnLoad(this.m_Token.Items);
            bag.Wealth.OnLoad(this.m_Token.Wealth);
            bag.Equipment.OnLoad(this.m_Token.Equipment);
            bag.Cooldowns.OnLoad(this.m_Token.Cooldowns);
        }
    }
}
