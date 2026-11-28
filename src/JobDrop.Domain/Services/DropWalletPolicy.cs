using System;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Enums;

namespace JobDrop.Domain.Services;

/// <summary>
/// Domain policy for wallet operations (bucket order, daily limits, etc.).
/// Delegates actual state mutations to the DropWalletBalance entity to respect encapsulation.
/// </summary>
public class DropWalletPolicy
{
    public const int DailyFreeTierCap = 20;
    public const int MaxDistinctCompaniesPerDay = 5;
    
    public static string GetBucketOrder() => "Special,Bonus,Daily";
    
    public bool CanConsume(DropWalletBalance wallet, int requested = 1)
    {
        return (wallet.DailyRemaining + wallet.BonusBalance + wallet.SpecialBalance) >= requested;
    }

    /// <summary>
    /// Consumes credit by delegating to the entity's TryConsumeCredit method.
    /// Returns the bucket consumed from, or throws if insufficient credits.
    /// </summary>
    public WalletBucket ConsumeCredit(DropWalletBalance wallet)
    {
        if (wallet.TryConsumeCredit(out var bucket))
        {
            return bucket;
        }
        
        throw new InvalidOperationException("Insufficient wallet credits");
    }

    /// <summary>
    /// Refunds credit by delegating to the entity's RefundCredit method.
    /// </summary>
    public void RefundCredit(DropWalletBalance wallet, WalletBucket bucket)
    {
        wallet.RefundCredit(bucket);
    }
}