// Fields that are built end to end but not shown yet. Turning one on is this one line.

// The client's Middle Name, on Client Information and on the client's form. While off, the forms do not
// send it either, so a middle name already on a record is left alone.
export const SHOW_MIDDLE_NAME = false;

// The GCS rate card (Bill Rate by Personnel Level), on Engagement Setup, the read-only view and the
// approver's packet. While off, the form does not send it, so a card already stored is left alone.
export const SHOW_BILL_RATES = false;

// The Billing Information card on the client's form. While off, the form says the mailing address is the
// billing address and asks for none; billing blocks already on a client are sent back untouched. The
// server's half is RemsFormPayloadValidator.AsksBillingInformation: turn both on together.
export const SHOW_BILLING_INFORMATION = false;
