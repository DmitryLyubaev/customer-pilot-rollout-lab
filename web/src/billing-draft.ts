export type BillingFacts = {
  visit: string;
  outcome: string;
  operation?: string | null;
  invoiceId?: string | null;
};

export const baselineReply = ({ visit }: BillingFacts) =>
  "We are reviewing " + visit + ". Please contact support for the next update.";

export function draftReply(facts: BillingFacts): string {
  const intro = facts.visit + " · ";
  switch (facts.outcome) {
    case "Verified":
      return intro + "Partner receipt " + facts.invoiceId + " matches the approved work order. Please check that invoice in the rehearsal.";
    case "Excluded":
      return intro + "The warranty visit is excluded from invoicing.";
    case "No intent":
      return intro + "The portal has no issue intent. Compare the approved work order before release.";
    default:
      return intro + "Invoice status is unknown. Keep the hold and look up original operation " +
        (facts.operation ?? "when it is identified") + ".";
  }
}
