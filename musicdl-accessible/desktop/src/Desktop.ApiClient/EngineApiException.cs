using System;

namespace Desktop.ApiClient
{
    public sealed class EngineApiException : Exception
    {
        public EngineApiException(string message, string code, int statusCode)
            : base(message)
        {
            Code = code;
            StatusCode = statusCode;
        }

        public string Code { get; }

        public int StatusCode { get; }
    }
}
