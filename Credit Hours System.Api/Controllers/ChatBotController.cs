using Credit_Hours_System.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;

namespace Credit_Hours_System.Api.Controllers
{
    public class ChatMessage
    {
        [Required]
        [StringLength(2000, MinimumLength = 1)]
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>Signed-in users can ask the assistant questions. Calls are rate limited per user to control cost.</summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.ChatBot)]
    public class ChatBotController : ControllerBase
    {
        private readonly ChatBotService chatBot;

        public ChatBotController(ChatBotService chatBot)
        {
            this.chatBot = chatBot;
        }

        [HttpPost]
        public async Task<ActionResult<string>> SendMessage([FromBody] ChatMessage chatMessage, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await chatBot.AskAsync(chatMessage.Message, cancellationToken));
            }
            catch (ChatBotUnavailableException ex)
            {
                return Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}
