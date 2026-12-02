namespace Credit_Hours_System.Api
{
    public static class RateLimitPolicies
    {
        /// <summary>Per-user limit on chatbot calls.</summary>
        public const string ChatBot = "chatbot";

        /// <summary>Per-IP limit on login, register and password-reset calls.</summary>
        public const string Auth = "auth";
    }
}
