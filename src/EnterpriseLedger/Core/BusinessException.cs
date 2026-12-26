using System;

namespace EnterpriseLedger.Core
{
    /// <summary>业务校验 / 业务规则异常：消息可直接展示给用户。</summary>
    public class BusinessException : Exception
    {
        public BusinessException(string message) : base(message) { }
        public BusinessException(string message, Exception innerException) : base(message, innerException) { }
    }
}
