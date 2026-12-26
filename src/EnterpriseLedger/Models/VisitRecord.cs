using System;

namespace EnterpriseLedger.Models
{
    /// <summary>走访记录：挂在企业下，包含走访日期（可空）与走访内容。</summary>
    public class VisitRecord
    {
        public long Id { get; set; }
        public long EnterpriseId { get; set; }
        public DateTime? VisitDate { get; set; }
        public string Content { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }

        public string EnterpriseName { get; set; }

        public string VisitDateText
        {
            get { return VisitDate.HasValue ? VisitDate.Value.ToString("yyyy-MM-dd") : ""; }
        }
    }
}
