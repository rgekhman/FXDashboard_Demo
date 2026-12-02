// WebAPIControllers/AuthController.cs
//
// All actions here are [AllowAnonymous] -- this is the one controller
// that has to be reachable without a token, since it's what ISSUES the
// token. Every other controller in this project requires
// authentication (see Program.cs's global auth requirement + each
// controller's [Authorize]/[Authorize(Roles = "Editor")] attribute).

using DashboardWebAPI.WebAPIAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Web;

namespace DashboardWebAPI.WebAPIControllers
{
    [ApiController]
    [Route("api/[controller]")]
    [AllowAnonymous]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly TokenService _tokenService;
        private readonly IEmailSender _emailSender;
        private readonly IConfiguration _config;

        public AuthController(
            UserManager<ApplicationUser> userManager,
            TokenService tokenService,
            IEmailSender emailSender,
            IConfiguration config)
        {
            _userManager = userManager;
            _tokenService = tokenService;
            _emailSender = emailSender;
            _config = config;
        }

        // POST: api/auth/register
        // Self-registration ALWAYS creates a Viewer-role account -- the
        // API never lets a caller assign themselves Editor. The one
        // Editor (Admin) account is created at startup from
        // appsettings.json's Admin:Username/Admin:Password -- see
        // Program.cs's bootstrap block.
        [HttpPost("register")]
        public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request)
        {
            // Honeypot check -- see RegisterRequest.Website's comment.
            // Same generic message a normal validation failure would
            // give, so a bot can't distinguish "caught by the honeypot"
            // from "just failed validation" and adapt around it.
            if (!string.IsNullOrWhiteSpace(request.Website))
            {
                return BadRequest("Registration failed. Please check your details and try again.");
            }

            if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Email)
                || string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest("Username, email, and password are all required.");
            }

            var user = new ApplicationUser
            {
                UserName = request.Username,
                Email = request.Email,
            };

            var result = await _userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                return BadRequest(string.Join(" ", result.Errors.Select(e => e.Description)));
            }

            await _userManager.AddToRoleAsync(user, "Viewer");

            string token = _tokenService.GenerateToken(user, new[] { "Viewer" });
            return Ok(new AuthResponse { Token = token, Username = user.UserName!, Role = "Viewer" });
        }

        // POST: api/auth/login
        // Accepts either username OR email in the "username" field --
        // common login UX where either works.
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
        {
            var user = await _userManager.FindByNameAsync(request.Username)
                ?? await _userManager.FindByEmailAsync(request.Username);

            if (user == null || !await _userManager.CheckPasswordAsync(user, request.Password))
            {
                // Same message for "no such user" and "wrong password" --
                // avoids confirming which usernames/emails exist.
                return Unauthorized("Invalid username or password.");
            }

            var roles = await _userManager.GetRolesAsync(user);

            user.LastLoginAt = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);

            string token = _tokenService.GenerateToken(user, roles);
            return Ok(new AuthResponse { Token = token, Username = user.UserName!, Role = roles.FirstOrDefault() ?? "Viewer" });
        }

        // POST: api/auth/forgot-password
        // ALWAYS returns the same generic response, whether or not the
        // email actually belongs to an account -- standard practice to
        // avoid leaking which emails are registered.
        [HttpPost("forgot-password")]
        public async Task<ActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user != null)
            {
                string token = await _userManager.GeneratePasswordResetTokenAsync(user);
                string encodedToken = HttpUtility.UrlEncode(token);
                string encodedEmail = HttpUtility.UrlEncode(request.Email);

                string frontendBaseUrl = _config["Frontend:BaseUrl"]
                    ?? throw new InvalidOperationException("Frontend:BaseUrl is not configured.");
                string resetLink = $"{frontendBaseUrl}/reset-password?email={encodedEmail}&token={encodedToken}";

                string htmlBody = $@"
                    <p>Someone requested a password reset for this account on the Forex Dashboard.</p>
                    <p>If this was you, click below to set a new password (link expires shortly):</p>
                    <p><a href=""{resetLink}"">Reset your password</a></p>
                    <p>If you didn't request this, you can safely ignore this email.</p>";

                try
                {
                    await _emailSender.SendEmailAsync(request.Email, "Reset your Forex Dashboard password", htmlBody);
                }
                catch (Exception ex)
                {
                    // Logged, not surfaced to the caller -- the generic
                    // response below stays the same either way, so a
                    // misconfigured SMTP setup doesn't leak account
                    // existence via a different error response.
                    Console.WriteLine($"Failed to send password reset email: {ex.Message}");
                }
            }

            return Ok(new { message = "If that email is registered, a password reset link has been sent." });
        }

        // POST: api/auth/reset-password
        [HttpPost("reset-password")]
        public async Task<ActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user == null)
            {
                // Same reasoning as ForgotPassword -- don't confirm/deny
                // account existence. An invalid token will also fail
                // ResetPasswordAsync below with the same-shaped error.
                return BadRequest("Invalid or expired reset link.");
            }

            var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
            if (!result.Succeeded)
            {
                return BadRequest("Invalid or expired reset link.");
            }

            return Ok(new { message = "Password reset successfully. You can now log in." });
        }
    }

    public class RegisterRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        // Honeypot -- a field named to look legitimate to automated form
        // fillers ("Website" is a classic bait name) but hidden from
        // real users via CSS on the frontend, so a human never sees or
        // fills it in. A bot blindly submitting every field on the form
        // fills this in; a real person never does. Non-empty = reject,
        // silently, with a generic message indistinguishable from an
        // ordinary validation failure -- doesn't tip the bot off to
        // adjust its behavior.
        public string? Website { get; set; }
    }

    public class LoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class ForgotPasswordRequest
    {
        public string Email { get; set; } = string.Empty;
    }

    public class ResetPasswordRequest
    {
        public string Email { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
    }

    public class AuthResponse
    {
        public string Token { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }
}
