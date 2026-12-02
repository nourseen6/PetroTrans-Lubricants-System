using PetroTrans.Domain;

namespace PetroTrans.Domain.Finance;

public static class TreasuryDirections
{
    public const string In = "in";
    public const string Out = "out";
}

public static class TreasuryAccounts
{
    public const string Cash = "cash";
    public const string Bank = "bank";

    public static string? Normalize(string? account)
    {
        var value = string.IsNullOrWhiteSpace(account) ? Cash : account.Trim().ToLowerInvariant();
        return value is Cash or Bank ? value : null;
    }
}

public static class TreasuryCategories
{
    public const string Sales = "sales";
    public const string Salaries = "salaries";
    public const string Rent = "rent";
    public const string OfficeExpense = "office_expense";
    public const string OfficePurchases = "office_purchases";
    public const string WarehouseExpense = "warehouse_expense";
    public const string CarExpense = "car_expense";
    public const string Deposit = "deposit";
    public const string Withdrawal = "withdrawal";
    public const string BankDeposit = "bank_deposit";
    public const string BankWithdrawal = "bank_withdrawal";
    public const string BankFees = "bank_fees";
    /// <summary>Correcting the cash balance (e.g. the opening balance); neither income nor expense.</summary>
    public const string BalanceAdjustment = "balance_adjustment";
    public const string SupplierPayment = "supplier_payment";
    public const string Other = "other";
    /// <summary>Money the owner (Mr. Nader) lends the company from his own pocket; income that must be paid back.</summary>
    public const string OwnerLoan = "owner_loan";
    /// <summary>Paying that loan back to the owner; money out, but not a running cost.</summary>
    public const string OwnerLoanRepayment = "owner_loan_repayment";

    /// <summary>Everything that belongs to the owner's own account page.</summary>
    public static readonly string[] OwnerAccount = [OwnerLoan, OwnerLoanRepayment, Withdrawal];

    public static readonly string[] Incoming = [Sales, Deposit, BankDeposit, BankWithdrawal, OwnerLoan, Other];
    public static readonly string[] Outgoing =
    [
        Salaries,
        Rent,
        OfficeExpense,
        OfficePurchases,
        WarehouseExpense,
        CarExpense,
        Withdrawal,
        BankDeposit,
        SupplierPayment,
        OwnerLoanRepayment,
        Other
    ];

    // Money that leaves the cash box or bank without being a running cost of the business:
    // goods bought (already counted as cost of goods), moving money between cash and bank,
    // the owner's personal withdrawals, and advances that come back.
    private static readonly HashSet<string> NotOperatingExpense = new(StringComparer.OrdinalIgnoreCase)
    {
        SupplierPayment,
        BankDeposit,
        BankWithdrawal,
        Deposit,
        Withdrawal,
        "employee_advance",
        BalanceAdjustment,
        OwnerLoanRepayment,
        Sales,
    };

    public static bool IsTransferCategory(string? category)
        => string.Equals(category, BankDeposit, StringComparison.OrdinalIgnoreCase)
            || string.Equals(category, BankWithdrawal, StringComparison.OrdinalIgnoreCase);

    /// <summary>The one rule for "is this outgoing movement an operating expense", used by every profit figure.</summary>
    public static bool IsOperatingExpense(string? category)
        => string.IsNullOrWhiteSpace(category) || !NotOperatingExpense.Contains(category);

    public static readonly string[] BankIncoming = [Sales, BankDeposit, OwnerLoan, Other];
    public static readonly string[] BankOutgoing = [BankWithdrawal, SupplierPayment, Salaries, BankFees, OwnerLoanRepayment, Other];

    public static bool IsAllowed(string direction, string? category, string account = TreasuryAccounts.Cash)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return true;
        }

        if (account == TreasuryAccounts.Bank)
        {
            return direction == TreasuryDirections.In
                ? BankIncoming.Contains(category)
                : BankOutgoing.Contains(category);
        }

        return direction == TreasuryDirections.In
            ? Incoming.Contains(category)
            : Outgoing.Contains(category);
    }

    public static string? Canonical(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return null;
        }

        return string.Equals(category.Trim(), Deposit, StringComparison.OrdinalIgnoreCase)
            ? BankDeposit
            : category.Trim();
    }

    public static bool MatchesFilter(string? entryCategory, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        if (string.Equals(Canonical(filter), BankDeposit, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(Canonical(entryCategory), BankDeposit, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(entryCategory, filter, StringComparison.OrdinalIgnoreCase);
    }

    public static bool LooksLikeBank(string? methodName)
    {
        if (string.IsNullOrWhiteSpace(methodName))
        {
            return false;
        }

        var name = methodName.Trim().Replace('أ', 'ا').Replace('إ', 'ا').ToLowerInvariant();
        return name.Contains("بنك", StringComparison.Ordinal)
            || name.Contains("bank", StringComparison.Ordinal)
            || name.Contains("تحويل", StringComparison.Ordinal)
            || name.Contains("insta", StringComparison.Ordinal)
            || name.Contains("فيزا", StringComparison.Ordinal)
            || name.Contains("visa", StringComparison.Ordinal);
    }
}

public sealed class TreasuryEntry : IAuditedEntity
{
    public Guid Id { get; set; }
    public DateTime OccurredOn { get; set; }
    public string Account { get; set; } = TreasuryAccounts.Cash;
    public string Direction { get; set; } = TreasuryDirections.In;
    public string? Category { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
    public string? SourceDocumentType { get; set; }
    public Guid? SourceDocumentId { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public int RowVersion { get; set; } = 1;
}
