using System;
using XMLAutoTagger.Domain.Common;

namespace XMLAutoTagger.Domain.Entities
{
    public class MenuGroup : BaseEntity
    {
        public Guid MenuGroupId { get; set; }
        public string GroupCode { get; set; } = string.Empty;
        public string GroupName { get; set; } = string.Empty;
        public short GroupOrder { get; set; } = 100;
        public bool IsActive { get; set; } = true;
    }
}
