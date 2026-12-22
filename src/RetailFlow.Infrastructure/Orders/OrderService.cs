using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using RetailFlow.Application.Common;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

internal interface IOrderReleaseHook
{
    Task OnBeforeSaveOrderReleaseAsync(Guid orderId, int attempt, CancellationToken cancellationToken);
}

public sealed partial class OrderService : IOrderService
{
    public const int MaxPageSize = 50;
    private const int ReservationSweepBatchSize = 50;
    private const int MaxOrderConcurrencyRetries = 3;

    private readonly RetailFlowDbContext _dbContext;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OrderService> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly IOrderReleaseHook? _releaseHook;

    public OrderService(
        RetailFlowDbContext dbContext,
        IServiceScopeFactory scopeFactory,
        ILogger<OrderService>? logger = null,
        TimeProvider? timeProvider = null)
        : this(dbContext, scopeFactory, logger, timeProvider, null)
    {
    }

    internal OrderService(
        RetailFlowDbContext dbContext,
        IServiceScopeFactory scopeFactory,
        ILogger<OrderService>? logger,
        TimeProvider? timeProvider,
        IOrderReleaseHook? releaseHook)
    {
        _dbContext = dbContext;
        _scopeFactory = scopeFactory;
        _logger = logger ?? NullLogger<OrderService>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _releaseHook = releaseHook;
    }
}
