using Credit_Hours_System.Api.CustomMiddlewareLogs;

namespace CHS.Tests
{
    public class SensitiveDataRedactorTests
    {
        [Fact]
        public void MasksPasswordsAndTokens_KeepsOtherFields()
        {
            var body = """{"userName":"ali","password":"P@ssw0rd!","confirmPassword":"P@ssw0rd!","token":"abc","courseCode":"CS101"}""";

            var redacted = SensitiveDataRedactor.Redact(body)!;

            Assert.DoesNotContain("P@ssw0rd!", redacted);
            Assert.DoesNotContain("abc", redacted);
            Assert.Contains("\"userName\":\"ali\"", redacted);
            Assert.Contains("\"courseCode\":\"CS101\"", redacted);
        }

        [Fact]
        public void MasksNestedValuesInArrays()
        {
            var body = """[{"user":{"Password":"secret1"}},{"apiKey":"k"}]""";

            var redacted = SensitiveDataRedactor.Redact(body)!;

            Assert.DoesNotContain("secret1", redacted);
            Assert.DoesNotContain("\"k\"", redacted);
        }

        [Fact]
        public void NonJsonBody_IsNotLogged()
        {
            Assert.Equal("[non-JSON body not logged]", SensitiveDataRedactor.Redact("password=hunter2"));
        }

        [Fact]
        public void LongBody_IsTruncated()
        {
            var body = "{\"data\":\"" + new string('x', 10_000) + "\"}";

            var redacted = SensitiveDataRedactor.Redact(body)!;

            Assert.True(redacted.Length < 4100);
            Assert.EndsWith("[truncated]", redacted);
        }
    }
}
