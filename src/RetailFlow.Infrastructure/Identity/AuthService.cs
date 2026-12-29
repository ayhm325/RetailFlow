using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed partial class AuthService : IAuthService
{
    private const int MaxMfaFailedAttempts = 5;
    private static readonly TimeSpan MfaLockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan PendingMfaSetupLifetime = TimeSpan.FromMinutes(15);
    private const string InternalLoginProvider = "[AspNetUserStore]";
    private const string AuthenticatorKeyTokenName = "AuthenticatorKey";
    private static readonly RetailFlowIdentityUser DummyPasswordUser = new()
    {
        Id = Guid.Empty,
        UserName = "dummy",
        Email = "dummy@invalid.local",
        DisplayName = "Dummy"
    };
    private static string? _dummyPasswordHash;

    private readonly RetailFlowDbContext _dbContext;
    private readonly UserManager<RetailFlowIdentityUser> _userManager;
    private readonly RoleManager<RetailFlowIdentityRole> _roleManager;
    private readonly SignInManager<RetailFlowIdentityUser> _signInManager;
    private readonly IPasswordHasher<RetailFlowIdentityUser> _passwordHasher;
    private readonly IIdentityLookupScopeAccessor _scopeAccessor;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IRetailFlowEmailSender _emailSender;
    private readonly IEmailCooldownStore _emailCooldownStore;
    private readonly EmailSettings _emailSettings;
    private readonly EmailOutboxOptions _emailOutboxOptions;
    private readonly PlatformSecurityOptions _platformSecurityOptions;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuthService> _logger;
    private readonly IPlatformAuditLogService _auditLogService;
    private readonly IMerchantMembershipService _merchantMembershipService;
    private readonly IStoreMembershipService _storeMembershipService;
    private readonly IMerchantMembershipSystemProvisioning _merchantMembershipProvisioning;
    private readonly IStoreMembershipSystemProvisioning _storeMembershipProvisioning;
    private readonly ICurrentActorAccessor? _currentActorAccessor;

    public AuthService(
        RetailFlowDbContext dbContext,
        UserManager<RetailFlowIdentityUser> userManager,
        RoleManager<RetailFlowIdentityRole> roleManager,
        SignInManager<RetailFlowIdentityUser> signInManager,
        IPasswordHasher<RetailFlowIdentityUser> passwordHasher,
        IIdentityLookupScopeAccessor scopeAccessor,
        IDataProtectionProvider dataProtectionProvider,
        IRetailFlowEmailSender emailSender,
        IEmailCooldownStore emailCooldownStore,
        IOptions<EmailSettings> emailSettings,
        IOptions<EmailOutboxOptions> emailOutboxOptions,
        IOptions<PlatformSecurityOptions> platformSecurityOptions,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider timeProvider,
        ILogger<AuthService> logger,
        IPlatformAuditLogService auditLogService,
        IMerchantMembershipService? merchantMembershipService = null,
        IStoreMembershipService? storeMembershipService = null,
        ICurrentActorAccessor? currentActorAccessor = null)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _signInManager = signInManager;
        _passwordHasher = passwordHasher;
        _scopeAccessor = scopeAccessor;
        _dataProtectionProvider = dataProtectionProvider;
        _emailSender = emailSender;
        _emailCooldownStore = emailCooldownStore;
        _emailSettings = emailSettings.Value;
        _emailOutboxOptions = emailOutboxOptions.Value;
        _platformSecurityOptions = platformSecurityOptions.Value;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
        _logger = logger;
        _auditLogService = auditLogService;
        _currentActorAccessor = currentActorAccessor;
        _merchantMembershipService = merchantMembershipService ?? new MerchantMembershipService(dbContext, timeProvider, currentActorAccessor);
        _storeMembershipService = storeMembershipService ?? new StoreMembershipService(dbContext, timeProvider, currentActorAccessor);
        _merchantMembershipProvisioning = _merchantMembershipService as IMerchantMembershipSystemProvisioning
            ?? new MerchantMembershipService(dbContext, timeProvider, currentActorAccessor);
        _storeMembershipProvisioning = _storeMembershipService as IStoreMembershipSystemProvisioning
            ?? new StoreMembershipService(dbContext, timeProvider, currentActorAccessor);
    }
}
