using System;

namespace SunGard.Adaptiv.Analytics.Models
{
    public class RolloverRule
    {
        public const char Delimiter = '|';
        public const string DaysBeforeMonthEndIdentifier = "M";

        private string[] elements;

        public RolloverRule(string definition)
        {
            this.Initialize(definition);
        }

        public enum RuleAction
        {
            DaysBeforeMonthEnd
        }

        public RuleAction CurrentRuleAction
        {
            get; set;
        }

        public int NumDays
        {
            get; set;
        }

        public bool Initialized
        {
            get; private set;
        }

        public static DateTime CalculateDaysBeforeMonthEnd(DateTime referenceDate, int numDays)
        {
            return new DateTime(referenceDate.Year, referenceDate.Month, 1).AddMonths(1).AddDays(-(numDays + 1));
        }

        public void Initialize(string definition)
        {
            if (string.IsNullOrEmpty(definition))
            {
                this.CurrentRuleAction = RuleAction.DaysBeforeMonthEnd;
                this.NumDays = 0;
                this.Initialized = false;
            }
            else
            {
                this.elements = definition.Split(Delimiter);
                this.CurrentRuleAction = RuleAction.DaysBeforeMonthEnd;

                switch (this.elements[0])
                {
                    case DaysBeforeMonthEndIdentifier:
                        this.NumDays = Convert.ToInt32(this.elements[1]);
                        break;
                }
                this.Initialized = true;
            }
        }

        public DateTime GetRolloverDate(DateTime referenceDate)
        {
            if (!this.Initialized)
                return referenceDate;

            return GetNextRolloverDate(referenceDate);
        }

        public bool IsRolloverDate(DateTime referenceDate)
        {
            return this.Initialized && referenceDate.ToShortDateString() == GetNextRolloverDate(referenceDate).ToShortDateString();
        }

        private DateTime GetNextRolloverDate(DateTime referenceDate)
        {
            DateTime next = DateTime.MinValue;
            switch (CurrentRuleAction)
            {
                case RuleAction.DaysBeforeMonthEnd:
                    if (this.elements.Length == 2)
                    {
                        next = CalculateDaysBeforeMonthEnd(referenceDate, Convert.ToInt32(elements[1]));
                        if (next >= referenceDate)
                            return next;
                        DateTime nextMonth = referenceDate.AddMonths(1);
                        return CalculateDaysBeforeMonthEnd(nextMonth, Convert.ToInt32(elements[1]));
                    }
                    return next;
                default:
                    return next;
            }
        }
    }
}