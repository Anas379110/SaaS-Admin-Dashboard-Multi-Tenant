using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using SaaS.Admin.Api.Data;

namespace SaaS.Admin.Api.Services;

public class JwtService
{
    private readonly string _secret;

    public JwtService(IConfiguration config)
    {
        _secret = (config["JWT_SECRET"] ?? "dev-only-secret-change-me").PadRight(32, '.');
    }

    public string Issue(User user, Guid? tenantId, TenantRole? role)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new("name", user.Name),
        };
        if (tenantId is Guid tid) claims.Add(new("tid", tid.ToString()));
        if (role is TenantRole r) claims.Add(new("role", r.ToString()));

        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            claims: claims, expires: DateTime.UtcNow.AddDays(7), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
