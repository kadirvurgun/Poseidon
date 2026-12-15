using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-12: requisition, request for quotation, comparison, purchase order, approval and goods receipt. Pure rules only.
// People decide: nothing is submitted, awarded, approved, issued or received by itself, and nobody approves what they wrote.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequisitionLineInput(Guid? ItemId, string? Description, string? Quantity, string? Unit, DateOnly? NeededBy, string? Urgency, string? CostCentre, string? Notes)
{ public override string ToString() => nameof(RequisitionLineInput); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequisitionContent([property: JsonRequired] string Title, string? Notes, [property: JsonRequired] RequisitionLineInput[] Lines)
{ public override string ToString() => nameof(RequisitionContent); }

public static class PurchasePolicy
{
    public const string ReadPermission = "purchase.read", RequestPermission = "purchase.request", RequestApprovePermission = "purchase.request.approve",
        BuyPermission = "purchase.buy", OrderApprovePermission = "purchase.order.approve";
    public const int MaxLines = 100, MaxSuppliers = 20;

    // ---- Requisition ----------------------------------------------------------------------
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Approved = "APPROVED", Rejected = "REJECTED", Cancelled = "CANCELLED";
    public static readonly string[] RequisitionStates = [Draft, Submitted, Approved, Rejected, Cancelled];
    public static readonly string[] Urgencies = ["ROUTINE", "URGENT", "CRITICAL"];
    public const string Manual = "MANUAL", FromSpare = "CRITICAL_SPARE", FromWorkOrder = "WORK_ORDER";
    public static readonly string[] Origins = [Manual, FromSpare, FromWorkOrder];

    private static bool Optional(string? text, int max) => text == null || text.Length <= max && RiskPolicy.TextLong(text);
    // A draft may be incomplete; what is written must be readable. Unknown quantities stay empty and stop the submission.
    public static Dictionary<string, string[]> DraftErrors(RequisitionContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!RiskPolicy.TextShort(c.Title)) errors["title"] = ["required"];
        if (!Optional(c.Notes, 2000)) errors["notes"] = ["invalid"];
        if (c.Lines is not { Length: <= MaxLines }) { errors["lines"] = ["invalid"]; return errors; }
        for (var i = 0; i < c.Lines.Length; i++)
        {
            var at = $"lines[{i}]."; if (c.Lines[i] is not { } l) { errors[$"lines[{i}]"] = ["invalid"]; continue; }
            if (l.ItemId == Guid.Empty) errors[at + "itemId"] = ["invalid_reference"];
            if (l.Description != null && !RiskPolicy.TextShort(l.Description)) errors[at + "description"] = ["invalid"];
            if (l.Quantity != null && !SupplyAmounts.Positive(l.Quantity, out _)) errors[at + "quantity"] = ["invalid_quantity"];
            if (l.Unit != null && (l.Unit.Length > 16 || !RiskPolicy.TextShort(l.Unit))) errors[at + "unit"] = ["invalid"];
            if (l.Urgency != null && !Urgencies.Contains(l.Urgency)) errors[at + "urgency"] = ["invalid"];
            if (l.CostCentre != null && (l.CostCentre.Length > 60 || !RiskPolicy.TextShort(l.CostCentre))) errors[at + "costCentre"] = ["invalid"];
            if (!Optional(l.Notes, 500)) errors[at + "notes"] = ["invalid"];
        }
        return errors;
    }
    // Cost centre and remarks are optional; everything else a buyer needs has to be there.
    public static string[] Missing(IReadOnlyList<RequisitionLineInput> lines)
    {
        if (lines.Count == 0) return ["lines"];
        var missing = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i]; var at = $"lines[{i}].";
            if (string.IsNullOrWhiteSpace(l.Description)) missing.Add(at + "description");
            if (l.Quantity == null) missing.Add(at + "quantity");
            if (string.IsNullOrWhiteSpace(l.Unit)) missing.Add(at + "unit");
            if (l.NeededBy == null) missing.Add(at + "neededBy");
            if (l.Urgency == null) missing.Add(at + "urgency");
        }
        return [.. missing];
    }

    public sealed record Step(string? To, string? Refusal)
    { public static Step No(string code) => new(null, code); }
    private static bool Reasoned(string? reason) => RiskPolicy.Reason(reason);
    private static bool NoteOk(string? reason) => reason == null || Reasoned(reason);
    public static readonly string[] RequisitionActions = ["SUBMIT", "RETURN", "APPROVE", "REJECT", "CANCEL"];
    public static bool RequisitionDecision(string action) => action is "APPROVE" or "REJECT" or "RETURN";
    // used: an open request for quotation or an order already works with this requisition.
    public static Step Requisition(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, string[] missing, bool used)
    {
        if (!RequisitionActions.Contains(action)) return Step.No("invalid_request");
        if (!NoteOk(reason)) return Step.No("invalid_reason");
        if (action is "RETURN" or "REJECT" or "CANCEL" && reason == null) return Step.No("reason_required");
        switch (action)
        {
            case "SUBMIT": return state != Draft ? Step.No("invalid_state") : missing.Length > 0 ? Step.No("required_fields_missing") : new(Submitted, null);
            case "CANCEL": return state is not (Draft or Submitted or Approved) ? Step.No("invalid_state") : used ? Step.No("requisition_in_use") : new(Cancelled, null);
        }
        if (state != Submitted) return Step.No("invalid_state");
        if (actor == Guid.Empty || authors.Contains(actor)) return Step.No("separation_of_duties");
        return new(action == "APPROVE" ? Approved : action == "REJECT" ? Rejected : Draft, null);
    }

    // ---- Request for quotation and comparison -------------------------------------------------
    public const string Sent = "SENT", Awarded = "AWARDED";
    public static readonly string[] RfqStates = [Draft, Sent, Awarded, Cancelled];
    public static readonly string[] RfqActions = ["SEND", "CANCEL"];
    // SEND records that the buyer sent it. The product sends nothing to a supplier by itself.
    public static Step Rfq(string state, string action, string? reason, int suppliers, int lines, bool ordered) =>
        !RfqActions.Contains(action) ? Step.No("invalid_request") : !NoteOk(reason) ? Step.No("invalid_reason") :
        action == "SEND" ? state != Draft ? Step.No("invalid_state") : suppliers == 0 || lines == 0 ? Step.No("required_fields_missing") : new(Sent, null) :
        reason == null ? Step.No("reason_required") : state is not (Draft or Sent or Awarded) ? Step.No("invalid_state") : ordered ? Step.No("rfq_has_orders") : new(Cancelled, null);

    public sealed record Offer(Guid QuotationId, decimal UnitPrice, string Currency, DateOnly ValidUntil);
    // One unit of From is Rate units of To, as the source stated on RateOn. It is used in this direction only.
    public sealed record RecordedRate(Guid Id, string From, string To, decimal Rate, DateOnly RateOn, DateTimeOffset RecordedAt);
    public const string Comparable = "COMPARABLE", NoRate = "NO_RATE", Expired = "EXPIRED";
    public sealed record ComparedOffer(Guid QuotationId, string State, decimal? Amount, Guid? RateId);
    // Lowest: every quotation with the lowest comparable price. Complete: every valid offer could be compared.
    public sealed record Comparison(string? Currency, ComparedOffer[] Offers, Guid[] Lowest, bool Complete);

    // Offers in one currency are compared as they are. Different currencies need the comparison currency and a recorded rate;
    // without one the offer says that it cannot be compared. Nothing is estimated.
    public static Comparison Compare(string? comparisonCurrency, IReadOnlyCollection<Offer> offers, IReadOnlyCollection<RecordedRate> rates, DateOnly today)
    {
        var valid = offers.Where(o => o.ValidUntil >= today).Select(o => o.Currency).Distinct(StringComparer.Ordinal).ToArray();
        var currency = valid.Length == 1 ? valid[0] : comparisonCurrency;
        var compared = offers.Select(o =>
        {
            if (o.ValidUntil < today) return new ComparedOffer(o.QuotationId, Expired, null, null);
            if (currency == null) return new(o.QuotationId, NoRate, null, null);
            if (o.Currency == currency) return new(o.QuotationId, Comparable, o.UnitPrice, null);
            var rate = rates.Where(r => r.From == o.Currency && r.To == currency && r.RateOn <= today).OrderByDescending(r => r.RateOn).ThenByDescending(r => r.RecordedAt).FirstOrDefault();
            return rate == null ? new(o.QuotationId, NoRate, null, null) : new(o.QuotationId, Comparable, o.UnitPrice * rate.Rate, rate.Id);
        }).ToArray();
        var lowest = compared.Where(o => o.State == Comparable).Select(o => o.Amount).Min();
        return new(currency, compared, lowest == null ? [] : [.. compared.Where(o => o.State == Comparable && o.Amount == lowest).Select(o => o.QuotationId)], compared.All(o => o.State != NoRate));
    }
    public const string LowestComparable = "LOWEST_COMPARABLE", NotLowest = "NOT_LOWEST", NotComparable = "NOT_COMPARABLE";
    public static readonly string[] AwardBases = [LowestComparable, NotLowest, NotComparable];
    // Anything but the lowest comparable offer needs a reason. While another valid offer cannot be compared the lowest is not known, so that needs one too.
    public static (string? Basis, string? Refusal) Award(Comparison c, Guid quotation, string? reason)
    {
        if (c.Offers.SingleOrDefault(o => o.QuotationId == quotation) is not { } chosen) return (null, "quotation_unavailable");
        if (chosen.State == Expired) return (null, "quotation_expired");
        if (!NoteOk(reason)) return (null, "invalid_reason");
        var basis = chosen.State == NoRate || !c.Complete ? NotComparable : c.Lowest.Contains(quotation) ? LowestComparable : NotLowest;
        return basis != LowestComparable && reason == null ? (null, "award_reason_required") : (basis, null);
    }

    // ---- Purchase order --------------------------------------------------------------------
    public const string Issued = "ISSUED", PartlyReceived = "PARTIALLY_RECEIVED", Received = "RECEIVED", Closed = "CLOSED";
    public static readonly string[] OrderStates = [Draft, Submitted, Approved, Issued, PartlyReceived, Received, Closed, Cancelled];
    public static readonly string[] OrderActions = ["SUBMIT", "RETURN", "APPROVE", "ISSUE", "REVISE", "CANCEL", "CLOSE"];
    public static bool OrderDecision(string action) => action is "APPROVE" or "RETURN";
    public static bool Receivable(string state) => state is Issued or PartlyReceived;
    // limitRefusal: what ApprovalLimit answered for this person and this order.
    public static Step Order(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, string? limitRefusal)
    {
        if (!OrderActions.Contains(action)) return Step.No("invalid_request");
        if (!NoteOk(reason)) return Step.No("invalid_reason");
        if (action is "RETURN" or "REVISE" or "CANCEL" or "CLOSE" && reason == null) return Step.No("reason_required");
        return action switch
        {
            "SUBMIT" => state == Draft ? new(Submitted, null) : Step.No("invalid_state"),
            "ISSUE" => state == Approved ? new(Issued, null) : Step.No("invalid_state"),
            // A changed order is a new revision and needs a new approval. Goods already received belong to the order as it was.
            "REVISE" => state is Approved or Issued ? new(Draft, null) : Step.No(state == PartlyReceived ? "order_has_receipts" : "invalid_state"),
            "CANCEL" => state is Draft or Submitted or Approved or Issued ? new(Cancelled, null) : Step.No(state is PartlyReceived or Received ? "order_has_receipts" : "invalid_state"),
            "CLOSE" => state == PartlyReceived ? new(Closed, null) : Step.No("invalid_state"),
            _ => state != Submitted ? Step.No("invalid_state") : actor == Guid.Empty || authors.Contains(actor) ? Step.No("separation_of_duties") :
                action == "RETURN" ? new(Draft, null) : limitRefusal != null ? Step.No(limitRefusal) : new(Approved, null)
        };
    }

    // ---- Goods receipt ---------------------------------------------------------------------
    public const string Other = "OTHER";
    public static readonly string[] DiscrepancyReasons = ["PARTIAL_DELIVERY", "SHORT_DELIVERY", "OVER_DELIVERY", "DAMAGED_IN_TRANSIT", "WRONG_ITEM", Other];
    public const string Partial = "PARTIAL", Over = "OVER", Damaged = "DAMAGED";
    public sealed record ReceiptCheck(decimal Received, decimal Damaged, decimal Accepted, string[] Discrepancies, string? Refusal)
    { public static ReceiptCheck No(string code) => new(0, 0, 0, [], code); }
    // Damaged goods are recorded but are neither accepted nor stocked, so they stay outstanding on the order.
    public static ReceiptCheck ReceiptLine(decimal ordered, decimal acceptedBefore, string? received, string? damaged, string? reasonCode, string? note)
    {
        if (!SupplyAmounts.Positive(received, out var all)) return ReceiptCheck.No("invalid_quantity");
        var broken = 0m; if (damaged != null && !SupplyAmounts.Quantity(damaged, out broken) || broken > all) return ReceiptCheck.No("invalid_quantity");
        if (reasonCode != null && !DiscrepancyReasons.Contains(reasonCode) || !NoteOk(note)) return ReceiptCheck.No("invalid_reason");
        var accepted = all - broken; var outstanding = Math.Max(0, ordered - acceptedBefore); var found = new List<string>();
        if (broken > 0) found.Add(Damaged);
        if (accepted > outstanding) found.Add(Over); else if (accepted < outstanding) found.Add(Partial);
        if (found.Count > 0 && reasonCode == null) return ReceiptCheck.No("discrepancy_reason_required");
        if (reasonCode == Other && note == null) return ReceiptCheck.No("reason_required");
        return new(all, broken, accepted, [.. found], null);
    }

    // What an order line asked for, what was accepted and what it costs: the facts a later invoice match compares with. Read only.
    public sealed record LineMatch(int LineNo, decimal Ordered, decimal Accepted, Money UnitPrice)
    {
        public decimal Outstanding => Math.Max(0, Ordered - Accepted);
        public Money OrderedValue => new(Ordered * UnitPrice.Amount, UnitPrice.Currency);
        public Money AcceptedValue => new(Accepted * UnitPrice.Amount, UnitPrice.Currency);
    }
    public static string ReceivedState(IEnumerable<LineMatch> lines) => lines.All(l => l.Outstanding == 0) ? Received : PartlyReceived;
}

// Who may approve an order of which amount. The company writes the limits, another person approves them; without an approved version nobody approves an order.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseLimit([property: JsonRequired] string Role, Guid? VesselId, [property: JsonRequired] string Currency, [property: JsonRequired] string MaximumAmount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseLimitContent([property: JsonRequired] string Title, [property: JsonRequired] string Basis, [property: JsonRequired] PurchaseLimit[] Limits)
{ public override string ToString() => nameof(PurchaseLimitContent); }

public static class PurchaseLimitPolicy
{
    public const int MaxLimits = 200;
    public static Dictionary<string, string[]> Validate(PurchaseLimitContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!RiskPolicy.TextShort(c.Title)) errors["title"] = ["required"];
        if (!RiskPolicy.TextLong(c.Basis)) errors["basis"] = ["required"];
        if (c.Limits is not { Length: > 0 and <= MaxLimits }) { errors["limits"] = ["required"]; return errors; }
        for (var i = 0; i < c.Limits.Length; i++)
        {
            var at = $"limits[{i}]."; if (c.Limits[i] is not { } l) { errors[$"limits[{i}]"] = ["invalid"]; continue; }
            if (!MembershipRoleBundles.Codes.Contains(l.Role)) errors[at + "role"] = ["invalid"];
            if (l.VesselId == Guid.Empty) errors[at + "vesselId"] = ["invalid_reference"];
            if (!IsoCurrency.IsCode(l.Currency)) errors[at + "currency"] = ["invalid_currency"];
            if (!SupplyAmounts.Limit(l.MaximumAmount, out _)) errors[at + "maximumAmount"] = ["invalid_amount"];
        }
        if (errors.Count == 0 && c.Limits.Select(l => (l.Role, l.VesselId, l.Currency)).Distinct().Count() != c.Limits.Length) errors["limits"] = ["duplicate"];
        return errors;
    }
    // A limit of the vessel replaces the general limit of the same role. An amount in another currency is never converted to fit a limit.
    public static string? Refusal(PurchaseLimitContent? limits, IReadOnlyCollection<string> roles, Guid vessel, Money total)
    {
        if (limits == null) return "approval_limits_not_configured";
        var mine = limits.Limits.Where(l => roles.Contains(l.Role) && l.Currency == total.Currency && (l.VesselId == null || l.VesselId == vessel)).GroupBy(l => l.Role)
            .Select(g => (g.FirstOrDefault(l => l.VesselId != null) ?? g.First()).MaximumAmount).ToArray();
        if (mine.Length == 0) return "approval_limit_not_granted";
        return mine.Any(m => SupplyAmounts.Limit(m, out var most) && total.Amount <= most) ? null : "approval_limit_exceeded";
    }
    public static string? DecisionRefusal(string state, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, bool synthetic = false) =>
        decision is not ("APPROVE" or "WITHDRAW") || !RiskPolicy.Reason(reason) ? "invalid_request" : decision == "WITHDRAW" ? state is CompanyRulePolicy.Draft or CompanyRulePolicy.Approved ? null : "invalid_state" :
        state != CompanyRulePolicy.Draft ? "invalid_state" : synthetic ? "limits_synthetic" : actor == Guid.Empty || authors.Contains(actor) ? "separation_of_duties" : null;
}
