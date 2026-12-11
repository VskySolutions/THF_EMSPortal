// The REMS request lifecycle codes, mirroring RemsRequestStatuses on the server.
export const REMS_STATUS = Object.freeze({
  /** With its initiator, not yet sent to the client. */
  DRAFT: "draft",
  /** The intake link has been emailed; the ball is with the client. */
  AWAITING_CUSTOMER: "awaiting_customer",
  /** The client's answers are in; the named admin is reviewing them. */
  ADMIN_REVIEW: "customer_submitted",
  /** The admin returned the engagement setup for rework, with a reason. */
  RETURNED_TO_INITIATOR: "returned_to_initiator",
  /** The initiator revised the setup; back with the admin to confirm. */
  AWAITING_ADMIN_CONFIRMATION: "awaiting_admin_confirmation",
  /** Routed to the approvers. Every field is read-only while a round is open. */
  PENDING_APPROVAL: "pending_approval",
  /** Enough approvers declined to close the round; back with the INITIATOR to rework the setup. */
  CHANGES_REQUESTED: "changes_requested",
  /** Fully approved (terminal). */
  APPROVED: "approved"
});

// A request is on exactly ONE list at any moment, decided by its status (the server cuts each list the
// same way): My Requests before review, COP Review while it is in review — a request its reviewer returned
// included — and Approvals from the moment it is routed, a declined one included.
const REMS_LISTS = Object.freeze([
  { key: "my", label: "My Requests", to: "/rems/partner", statuses: [REMS_STATUS.DRAFT, REMS_STATUS.AWAITING_CUSTOMER] },
  {
    key: "review",
    label: "COP Review",
    to: "/rems/ems-review",
    statuses: [REMS_STATUS.ADMIN_REVIEW, REMS_STATUS.AWAITING_ADMIN_CONFIRMATION, REMS_STATUS.RETURNED_TO_INITIATOR]
  },
  {
    key: "approvals",
    label: "Approvals",
    to: "/rems/approvals",
    statuses: [REMS_STATUS.PENDING_APPROVAL, REMS_STATUS.CHANGES_REQUESTED, REMS_STATUS.APPROVED]
  }
]);

/** The list a request with this status is on: { key, label, to, statuses }. */
export const remsListOf = (status) => REMS_LISTS.find((l) => l.statuses.includes(status)) || REMS_LISTS[0];

/** The statuses one list holds, by its key: "my", "review" or "approvals". */
export const remsListStatuses = (key) => REMS_LISTS.find((l) => l.key === key)?.statuses || [];

/** The two stages where the setup is with its initiator and only the setup may be edited. */
export const REMS_REWORK_STATUSES = Object.freeze([
  REMS_STATUS.RETURNED_TO_INITIATOR,
  REMS_STATUS.CHANGES_REQUESTED
]);
