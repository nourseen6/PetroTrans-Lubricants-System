using Microsoft.EntityFrameworkCore;
using PetroTrans.Application.Operations;
using PetroTrans.Domain.Finance;
using PetroTrans.Infrastructure.Persistence;

namespace PetroTrans.Infrastructure.Operations;

/// <summary>
/// Reads the owner's own movements out of the treasury books (cash box and bank). It only reads:
/// loans, repayments and personal withdrawals are saved through the normal treasury entry, so the
/// cash and bank balances stay the single source of truth.
/// </summary>
public sealed class OwnerAccountService : IOwnerAccountService
{
    private readonly AppDbContext _db;

    public OwnerAccountService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<OwnerAccountDto> GetAsync(DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default)
    {
        var categories = TreasuryCategories.OwnerAccount;
        var rows = await _db.TreasuryEntries.AsNoTracking()
            .Where(x => x.Category != null && categories.Contains(x.Category))
            .OrderBy(x => x.OccurredOn)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        // The balance runs over the whole history, so a filtered period still shows what is owed today.
        var running = 0m;
        var all = new List<OwnerAccountEntryDto>(rows.Count);
        foreach (var row in rows)
        {
            if (row.Category == TreasuryCategories.OwnerLoan) running += row.Amount;
            else if (row.Category == TreasuryCategories.OwnerLoanRepayment) running -= row.Amount;
            all.Add(new OwnerAccountEntryDto(row.Id, row.OccurredOn, row.Category!, row.Description, row.Amount, row.Notes, row.Account, running));
        }

        IEnumerable<OwnerAccountEntryDto> visible = all;
        if (from is { } f) visible = visible.Where(x => x.OccurredOn.Date >= f.Date);
        if (to is { } t) visible = visible.Where(x => x.OccurredOn.Date <= t.Date);
        var entries = visible.ToList();

        var loans = entries.Where(x => x.Category == TreasuryCategories.OwnerLoan).Sum(x => x.Amount);
        var repaid = entries.Where(x => x.Category == TreasuryCategories.OwnerLoanRepayment).Sum(x => x.Amount);
        var withdrawals = entries.Where(x => x.Category == TreasuryCategories.Withdrawal).Sum(x => x.Amount);
        return new OwnerAccountDto(from, to, loans, repaid, running, withdrawals, entries);
    }
}
