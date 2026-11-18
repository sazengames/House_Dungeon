using System;
using UnityEngine;

namespace GameCreator.Runtime.Inventory
{
    [Serializable]
    public class BagShapeGrid : TBagShapeWithWeight
    {
        [SerializeField] private int m_Width = 8;
        [SerializeField] private int m_Height = 6;
        
        // PROPERTIES: ----------------------------------------------------------------------------

        public override int MaxWidth => this.m_Width;
        public override int MaxHeight => this.m_Height;

        public override bool HasInfiniteWidth => false;
        public override bool HasInfiniteHeight => false;

        // DEMON INCURSION: growth stops at the Bag Grid Rules limits.
        public override bool CanIncreaseWidth => this.LimitWidth <= 0 || this.m_Width < this.LimitWidth;
        public override bool CanDecreaseWidth => false;
        
        public override bool CanIncreaseHeight => this.LimitHeight <= 0 || this.m_Height < this.LimitHeight;
        public override bool CanDecreaseHeight => this.m_Height > 1; // DEMON INCURSION: was false

        // METHODS: -------------------------------------------------------------------------------
        
        public override bool IncreaseWidth(int numColumns)
        {
            if (!this.CanIncreaseWidth) return false;
            if (this.LimitWidth > 0) numColumns = Math.Min(numColumns, this.LimitWidth - this.m_Width); // DEMON INCURSION
            if (numColumns <= 0) return false;
            this.m_Width += numColumns;
            
            this.ExecuteEventChange();
            return true;
        }

        public override bool DecreaseWidth(int numColumns) => false;

        public override bool IncreaseHeight(int numRows)
        {
            if (!this.CanIncreaseHeight) return false;
            if (this.LimitHeight > 0) numRows = Math.Min(numRows, this.LimitHeight - this.m_Height); // DEMON INCURSION
            if (numRows <= 0) return false;
            this.m_Height += numRows;
            
            this.ExecuteEventChange();
            return true;
        }
        
        // DEMON INCURSION: rows can be removed (at least 1 row stays). The bottom rows go away;
        // use the Decrement Bag Height instruction, which moves their items out first.
        public override bool DecreaseHeight(int numRows)
        {
            if (!this.CanDecreaseHeight) return false;
            numRows = Math.Min(numRows, this.m_Height - 1);
            if (numRows <= 0) return false;
            this.m_Height -= numRows;

            this.ExecuteEventChange();
            return true;
        }

        // DEMON INCURSION: limits come from an optional Bag Grid Rules component on the bag.
        private BagGridRules Rules => this.Bag != null ? this.Bag.GetComponent<BagGridRules>() : null;
        private int LimitWidth => this.Rules != null ? this.Rules.MaxWidth : 0;
        private int LimitHeight => this.Rules != null ? this.Rules.MaxHeight : 0;
    }
}