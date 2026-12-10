<template>
  <!-- Read-only, grouped presentation of the in-progress payload for the public form's Review step
       (AC-REMS-024.7). -->
  <div>
    <div v-for="g in groups" :key="g.title" class="review-group">
      <div class="review-group__title">
        <q-icon :name="g.icon" size="18px" class="q-mr-xs" />{{ g.title }}
      </div>

      <div v-if="g.kind === 'fields'" class="review-group__body">
        <div v-for="r in g.rows" :key="r.label" class="field-row">
          <div class="rems-label">{{ r.label }}</div>
          <div class="rems-value">
            {{ r.value }}
            <!-- The option item's own description, where the value came from a list that has one. -->
            <template v-if="r.hint">
              <q-icon name="o_info" size="14px" class="rems-value__info" />
              <q-tooltip anchor="top middle" self="bottom middle" max-width="320px" :delay="300">
                {{ r.hint }}
              </q-tooltip>
            </template>
          </div>
        </div>
      </div>

      <!-- Each billing block as the form asks it: who the invoice is for, then where it goes. -->
      <div v-else-if="g.kind === 'billing'" class="review-billing">
        <div v-for="(b, i) in g.rows" :key="i" :class="{ 'review-person': g.rows.length > 1 }">
          <div v-if="b.title" class="review-people__title">{{ b.title }}</div>
          <div class="review-group__body">
            <div class="field-row">
              <div class="rems-label">Name</div>
              <div class="rems-value">
                <app-name-with-suffix v-if="b.name" :name="b.name" :suffix="b.suffix" />
                <template v-else>—</template>
              </div>
            </div>
            <div v-for="r in b.fields" :key="r.label" class="field-row" :class="{ 'field-row--wide': r.wide }">
              <div class="rems-label">{{ r.label }}</div>
              <div class="rems-value">{{ r.value }}</div>
            </div>
          </div>
        </div>
      </div>

      <div v-else-if="g.kind === 'contacts'">
        <div v-if="g.rows.length" class="column q-gutter-sm">
          <div v-for="r in g.rows" :key="r.role" class="role-row">
            <div class="rems-label">{{ r.role }}<span v-if="r.isRequired" class="text-red-6"> *</span></div>
            <div class="rems-value"><app-name-with-suffix :name="r.name" :suffix="r.suffix" /></div>
            <div class="text-caption text-grey-7">{{ r.email || "no email" }} · {{ formatPhone(r.phone) || "no phone" }}</div>
          </div>
        </div>
        <div v-else class="text-grey-6">No additional contacts provided.</div>
      </div>

      <!-- The other people on this return, several to a row. -->
      <div v-else-if="g.kind === 'individuals'" class="review-people__grid">
        <div v-for="p in g.rows" :key="p.key" class="review-person">
          <div class="person-head">
            <span class="rems-value text-weight-medium person-head__name">{{ p.name }}</span>
            <q-badge
              v-if="p.type" :label="p.type" color="blue-grey-1" text-color="blue-grey-8"
              class="person-head__type"
            />
          </div>
          <div class="text-caption text-grey-7 ellipsis">
            {{ p.email || "no email" }}<template v-if="p.phone"> · {{ formatPhone(p.phone) }}</template>
          </div>
          <div class="text-caption text-grey-8">
            {{ p.filing }}<template v-if="p.minor"> · {{ p.minor }}</template> · {{ p.billing }}
          </div>
          <div v-if="p.billedTo" class="text-caption text-grey-7 ellipsis">Billed to {{ p.billedTo }}</div>
        </div>
      </div>

      <div v-else-if="g.kind === 'entities'">
        <div v-if="g.rows.length" class="column q-gutter-sm">
          <q-card v-for="(e, i) in g.rows" :key="e.key || i" flat bordered class="q-pa-sm entity-card">
            <div class="rems-value text-weight-medium">{{ e.name || "Unnamed entity" }}</div>
            <div v-for="r in e.rows" :key="r.label" class="field-row field-row--dense">
              <div class="rems-label">{{ r.label }}</div>
              <div class="rems-value">{{ r.value }}</div>
            </div>
          </q-card>
        </div>
        <div v-else class="text-grey-6">{{ g.emptyText || "No other entities provided." }}</div>
      </div>

      <!-- People belonging to a FIELDS group — the addressees, under the addresses they are the other
           half of. -->
      <div v-if="g.people && g.people.length" class="review-people">
        <div class="review-people__title">{{ g.peopleTitle }}</div>
        <div class="review-people__grid">
          <div v-for="(person, i) in g.people" :key="i" class="review-person">
            <div class="rems-label">{{ person.role }}</div>
            <div class="rems-value"><app-name-with-suffix :name="person.name" :suffix="person.suffix" /></div>
            <!-- The phone only where one was given: the billing block never asks for it. -->
            <div class="text-caption text-grey-7">
              {{ person.email || "no email" }}<template v-if="person.phone"> · {{ formatPhone(person.phone) }}</template>
            </div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup>
import { formatPhone } from "utils/phoneNumber";
import { computed } from "vue";
import { addressText, billingAddressList, addresseeParts } from "modules/rems/remsAddress";
import { formatDateOnly } from "composables/useDateFormat";
import { isBusinessEntityType } from "modules/rems/useRemsMeta";
import {
  answeredRoleKeys, normalizeRoles, roleDefsFor, roleHasAny, roleNameParts
} from "modules/rems/remsContactRoles";
import { additionalIndividualHasData, individualSummary } from "modules/rems/useRemsIntakeForm";
import AppNameWithSuffix from "components/common/AppNameWithSuffix.vue";
import { SHOW_MIDDLE_NAME, SHOW_BILLING_INFORMATION } from "modules/rems/remsFeatureFlags";

const props = defineProps({
  payload: { type: Object, required: true },
  entityType: { type: String, default: "" },
  // The locked request email, shown on the Contact row (the payload email is a courtesy echo only).
  lockedEmail: { type: String, default: "" },
  // The referral-source list, passed down rather than resolved here.
  referralSources: { type: Array, default: () => [] }
});

const isIndividual = computed(() => props.entityType === "individual");
const isBusiness = computed(() => isBusinessEntityType(props.entityType));
const isGovernment = computed(() => props.entityType === "government");

const referralOption = (v) => props.referralSources.find((o) => o.value === v);
// Falls back to the raw value: drafts saved before this was a picker hold free text the client typed.
const referralSourceLabel = (v) => (v ? (referralOption(v)?.label || v) : "—");
const referralSourceHint = (v) => (v ? (referralOption(v)?.description || "") : "");

const val = (v) => (v == null || String(v).trim() === "" ? "—" : v);

// Calendar dates read MM/DD/YYYY and are never timezone-shifted — see formatDateOnly.
const dateOnly = formatDateOnly;

// The role labels, order and required set come from modules/rems/remsContactRoles — the same definition
// the form above is rendered from, so review shows the questions that were actually asked.

const groups = computed(() => {
  const p = props.payload || {};
  const result = [];

  // Contact. An individual's name is reviewed as the two parts they typed, so an error in either one is
  // visible where it was made; every other entity type has the one name it gave.
  const contact = isIndividual.value
    ? [
      { label: "First Name", value: val(p.clientFirstName) },
      ...(SHOW_MIDDLE_NAME ? [{ label: "Middle Name", value: val(p.clientMiddleName) }] : []),
      { label: "Last Name", value: val(p.clientLastName) },
      { label: "Suffix", value: val(p.clientSuffix) }
    ]
    : [{ label: "Client/Entity Name", value: val(p.clientName) }];
  contact.push(
    { label: "Email (locked)", value: val(props.lockedEmail || p.email) },
    { label: "Phone Number", value: val(formatPhone(p.mobileNumber)) },
    { label: "Referral Source", value: referralSourceLabel(p.referralSource), hint: referralSourceHint(p.referralSource) },
    { label: "Referral Details", value: val(p.referralSourceDetail) }
  );
  if (isIndividual.value) {
    // The courtesy title the name box used to ask for, before it asked for a generational suffix.
    if (p.clientPrefix) contact.push({ label: "Prefix", value: p.clientPrefix });
    // The spouse is asked for once, in the Spouse & More Individuals card, and is reviewed in its own group
    // below.
    if (p.spouseName) contact.push({ label: "Spouse Name", value: p.spouseName });
    if (p.spouseEmail) contact.push({ label: "Spouse Email Address", value: p.spouseEmail });
    if (p.spousePhone) contact.push({ label: "Spouse Phone", value: formatPhone(p.spousePhone) });
  }
  if (isBusiness.value) contact.push({ label: "EIN", value: val(p.ein) });
  result.push({ title: "Contact", icon: "o_person", kind: "fields", rows: contact });

  // Addresses.
  const roles = normalizeRoles(p.roles);
  const addressRows = [{ label: "Physical Address", value: addressText(p.physicalAddress) }];
  addressRows.push({
    label: "Mailing Address",
    value: p.mailingSameAsPhysical ? "Same as physical address" : addressText(p.mailingAddress)
  });
  const billing = billingAddressList(p);
  // While billing is not asked, a client with no billing block is invoiced at the mailing address.
  const billingShown = SHOW_BILLING_INFORMATION || billing.length > 0;
  if (!billingShown) addressRows.push({ label: "Billing Address", value: "Same as mailing address" });
  result.push({ title: "Physical & Mailing Addresses", icon: "o_place", kind: "fields", rows: addressRows });

  // Billing — a card of its own, because it is a whole answer of its own: who each invoice is for, and
  // where it goes.
  // Numbered only where there is more than one — a "1" over a lone block answers a question nobody asked.
  const billingBlocks = (billing.length ? billing : [null]).map((b, i) => ({
    title: billing.length > 1 ? `Billing Information ${i + 1}` : "",
    ...addresseeParts(b),
    fields: [
      { label: "Email Address", value: val(b?.email) },
      { label: "Phone Number", value: val(formatPhone(b?.phone)) },
      { label: "Address", value: b ? addressText(b) : "—", wide: true }
    ]
  }));
  if (billingShown) {
    result.push({ title: "Billing Information", icon: "o_receipt_long", kind: "billing", rows: billingBlocks });
  }

  // Spouse & more individuals — everyone else on this return. Shown for an individual, and only where
  // they named somebody: a card saying "nobody" is a card about a question they answered No to.
  const individuals = (p.additionalIndividuals || []).filter(additionalIndividualHasData);
  if (isIndividual.value && individuals.length) {
    result.push({
      title: "Spouse & More Individuals",
      icon: "o_family_restroom",
      kind: "individuals",
      rows: individuals.map(individualSummary)
    });
  }

  // Contract Details (Government)
  if (isGovernment.value) {
    result.push({
      title: "Contract Details",
      icon: "o_gavel",
      kind: "fields",
      rows: [
        { label: "Contract Start Date", value: dateOnly(p.contractStartDate) },
        { label: "Contract End Date", value: dateOnly(p.contractEndDate) },
        { label: "Original Term", value: val(p.originalTerm) },
        { label: "Renewal Terms", value: val(p.renewalTerms) },
        { label: "PO Start Date", value: dateOnly(p.poStartDate) },
        { label: "PO End Date", value: dateOnly(p.poEndDate) }
      ]
    });
  }

  // Additional Contacts (role contacts, in group order).
  const contactRows = roleDefsFor(props.entityType, answeredRoleKeys(roles))
    .filter((def) => roleHasAny(roles[def.key]))
    .map((def) => ({
      role: def.label,
      isRequired: def.required,
      ...roles[def.key],
      ...roleNameParts(roles[def.key])
    }));
  // Absent entirely where the group is asked for none — an individual, whose own details are the first
  // card and whose family is a card of its own.
  if (contactRows.length || roleDefsFor(props.entityType).length) {
    result.push({ title: "Additional Contacts", icon: "o_groups", kind: "contacts", rows: contactRows });
  }

  // Other Entities — a contact each, not a second set of business details.
  const entities = (p.relatedEntities || [])
    .filter((e) => [e.fullName, e.emailAddress, e.phoneNumber].some((x) => x && String(x).trim()))
    .map((e, i) => {
      const rows = [];
      if (e.emailAddress) rows.push({ label: "Email Address", value: e.emailAddress });
      if (e.phoneNumber) rows.push({ label: "Phone Number", value: formatPhone(e.phoneNumber) });
      return { key: e.sourceKey || `entity-${i}`, name: e.fullName, rows };
    });
  if (!isIndividual.value || entities.length) {
    result.push({ title: "Other Entities", icon: "o_apartment", kind: "entities", rows: entities });
  }

  // The billing answers a payload gave under questions the form no longer asks: the two plain boxes that
  // preceded the billing-contact block.
  const retiredBilling = (p.additionalBillingContacts || []).filter(roleHasAny);
  if (p.billingContactName || p.billingEmail || retiredBilling.length) {
    result.push({
      title: "Billing (as previously given)",
      icon: "o_receipt_long",
      kind: "fields",
      rows: [
        { label: "Billing Contact", value: val(p.billingContactName) },
        { label: "Billing Email", value: val(p.billingEmail) }
      ],
      people: retiredBilling.map((role, i) => ({
        role: `Billing Contact ${i + 2}`,
        ...roleNameParts(role),
        email: role.email,
        phone: role.phone
      })),
      peopleTitle: "Also invoiced"
    });
  }

  return result;
});
</script>

<style scoped>
.review-group {
  margin-bottom: 18px;
}
.review-group__title {
  display: flex;
  align-items: center;
  font-size: 13px;
  font-weight: 600;
  color: var(--q-primary);
  text-transform: uppercase;
  letter-spacing: 0.03em;
  border-bottom: 1px solid #e0e6ed;
  padding-bottom: 4px;
  margin-bottom: 10px;
}
.review-group__body {
  display: grid;
  /* auto-fit rather than a hard pair: two columns of a phone-width dialog leave each answer about a
     hundred and thirty pixels wide, which wraps an email address over three lines. Under the minimum it
     drops to one column and every label keeps its value beside it. */
  grid-template-columns: repeat(auto-fit, minmax(190px, 1fr));
  gap: 10px 24px;
}
.review-billing {
  display: grid;
  gap: 10px;
}
/* An address is a sentence, not a value: it takes the row. */
.field-row--wide { grid-column: 1 / -1; }
.field-row--dense {
  margin-top: 4px;
}

/* The addressees sit under the addresses they belong to, but outside their grid: a person is not a
   field, and putting several of them in it was what made the section unreadable. */
.review-people { margin-top: 14px; }
.review-people__title {
  font-size: 12px;
  font-weight: 600;
  color: var(--ink-500, #5a6675);
  margin-bottom: 8px;
}
.review-people__grid {
  display: grid;
  /* The same auto-fit rule as the field grid, at a wider minimum: a card carries a whole email address on
     one line, and below the minimum it drops to a single column rather than wrapping every one of them. */
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 10px;
}
.review-person {
  border: 1px solid #e0e6ed;
  border-radius: 8px;
  padding: 8px 10px;
  background: #fbfcfd;
}
/* The name and what the person IS, on one line. The name takes the room and truncates; the badge keeps
   its width, because "Spouse" cut to "Spo…" is the one word on the card that cannot be guessed from the
   rest of it. */
.person-head {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
/* Truncated here rather than with the `ellipsis` utility: .rems-value sets white-space: pre-wrap at the
   same specificity, so whichever stylesheet loaded last would decide whether a long name wraps the card
   to two lines. Said explicitly, it cannot. */
.person-head__name {
  min-width: 0;
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.person-head__type {
  flex: 0 0 auto;
  font-size: 10px;
  font-weight: 600;
  letter-spacing: 0.02em;
}
</style>
