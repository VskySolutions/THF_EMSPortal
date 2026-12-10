<template>
  <!-- The client's submitted COP form, read-only, rendered from the immutable submission. -->
  <div class="sfp">
    <div v-if="loading" class="row flex-center q-pa-xl"><q-spinner color="primary" size="32px" /></div>

    <q-banner v-else-if="errorMsg" dense class="bg-red-1 text-red-9 rounded-borders">
      <template #avatar><q-icon name="o_error" color="red-9" /></template>
      {{ errorMsg }}
    </q-banner>

    <template v-else-if="view">
      <!-- Summary. -->
      <div class="row items-center q-col-gutter-sm q-mb-md">
        <div class="col text-grey-8">
          <span class="text-weight-medium">
            <app-name-with-suffix
              v-if="clientName.name" :name="clientName.name" :suffix="clientName.suffix"
            />
            <template v-else>{{ view.remsNumber }}</template>
          </span>
          <span class="text-grey-6"> · {{ view.remsNumber }}</span>
        </div>
        <div class="col-auto text-caption text-grey-7">{{ receivedNote }}</div>
      </div>

      <!-- Said before the answers, not after them: a reader checking an EIN against the setup needs to know
           whether it is the client's own answer or a colleague's correction of it BEFORE they read it. -->
      <q-banner v-if="view.editedBy" dense class="sfp-edited q-mb-md rounded-borders">
        <template #avatar><q-icon name="o_edit_note" color="amber-9" /></template>
        Corrected by {{ view.editedBy }} on {{ fmt.formatDateTime(view.editedOnUtc) }} — these are no
        longer only the client's own answers.
      </q-banner>

      <!-- Grouped in the order the client was asked, so the admin reads the answers as they were given. -->
      <div v-for="g in groups" :key="g.title" class="submitted-group">
        <div class="submitted-group__title">
          <q-icon :name="g.icon" size="18px" class="q-mr-xs" />{{ g.title }}
        </div>

        <div v-if="g.kind === 'fields'" class="submitted-group__body">
          <div v-for="r in g.rows" :key="r.label" class="field-row">
            <div class="rems-label">{{ r.label }}</div>
            <div class="rems-value">
              <app-email v-if="isEmailRow(r)" :email="String(r.value)" />
              <template v-else>{{ r.value }}</template>
            </div>
          </div>
        </div>

        <!-- Each billing block as the form asks it: who the invoice is for, then where it goes. -->
        <div v-else-if="g.kind === 'billing'" class="submitted-billing">
          <div v-for="(b, i) in g.rows" :key="i" :class="{ 'submitted-person': g.rows.length > 1 }">
            <div v-if="b.title" class="submitted-people__title">{{ b.title }}</div>
            <div class="submitted-group__body">
              <div class="field-row">
                <div class="rems-label">Name</div>
                <div class="rems-value">
                  <app-name-with-suffix v-if="b.name" :name="b.name" :suffix="b.suffix" />
                  <template v-else>—</template>
                </div>
              </div>
              <div v-for="r in b.fields" :key="r.label" class="field-row" :class="{ 'field-row--wide': r.wide }">
                <div class="rems-label">{{ r.label }}</div>
                <div class="rems-value">
                  <app-email v-if="isEmailRow(r)" :email="String(r.value)" />
                  <template v-else>{{ r.value }}</template>
                </div>
              </div>
            </div>
          </div>
        </div>

        <div v-else-if="g.kind === 'contacts'">
          <div v-if="g.rows.length" class="column q-gutter-sm">
            <div v-for="r in g.rows" :key="r.role" class="role-row">
              <div class="rems-label">{{ r.role }}</div>
              <div class="rems-value"><app-name-with-suffix :name="r.name" :suffix="r.suffix" /></div>
              <div class="text-caption text-grey-7"><app-email :email="r.email || ''" empty="no email" /> · {{ formatPhone(r.phone) || "no phone" }}</div>
            </div>
          </div>
          <div v-else class="text-grey-6">No contacts provided.</div>
        </div>

        <!-- The other people on this return, several to a row and four short lines each. -->
        <div v-else-if="g.kind === 'individuals'" class="submitted-people__grid">
          <div v-for="p in g.rows" :key="p.key" class="submitted-person">
            <div class="person-head">
              <span class="rems-value text-weight-medium person-head__name">{{ p.name }}</span>
              <q-badge
                v-if="p.type" :label="p.type" color="blue-grey-1" text-color="blue-grey-8"
                class="person-head__type"
              />
            </div>
            <div class="text-caption text-grey-7 ellipsis">
              <app-email :email="p.email || ''" empty="no email" /><template v-if="p.phone"> · {{ formatPhone(p.phone) }}</template>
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
                <div class="rems-value">
                  <app-email v-if="isEmailRow(r)" :email="String(r.value)" />
                  <template v-else>{{ r.value }}</template>
                </div>
              </div>
            </q-card>
          </div>
          <div v-else class="text-grey-6">{{ g.emptyText || "No other entities provided." }}</div>
        </div>

        <!-- People belonging to a FIELDS group — the addressees, under the addresses they are the other
             half of. -->
        <div v-if="g.people && g.people.length" class="submitted-people">
          <div class="submitted-people__title">{{ g.peopleTitle }}</div>
          <div class="submitted-people__grid">
            <div v-for="(person, i) in g.people" :key="i" class="submitted-person">
              <div class="rems-label">{{ person.role }}</div>
              <div class="rems-value"><app-name-with-suffix :name="person.name" :suffix="person.suffix" /></div>
              <!-- The phone only where one was given: the billing block never asks for it. -->
              <div class="text-caption text-grey-7">
                <app-email :email="person.email || ''" empty="no email" /><template v-if="person.phone"> · {{ formatPhone(person.phone) }}</template>
              </div>
            </div>
          </div>
        </div>
      </div>
    </template>
  </div>
</template>

<script setup>
import { formatPhone } from "utils/phoneNumber";
import AppEmail from "components/common/AppEmail.vue";
// Renders one REMS request's submitted client form.
import { ref, computed, watch } from "vue";
import { remsApi, getApiErrorMessage } from "services/api";
import { useDateFormat, formatDateOnly } from "composables/useDateFormat";
import { useRemsMeta, isBusinessEntityType } from "modules/rems/useRemsMeta";
import { addressText, billingAddressList, addresseeParts } from "modules/rems/remsAddress";
import {
  answeredRoleKeys, normalizeRoles, roleDefsFor, roleHasAny, roleNameParts
} from "modules/rems/remsContactRoles";
import { additionalIndividualHasData, individualSummary } from "modules/rems/useRemsIntakeForm";
import AppNameWithSuffix from "components/common/AppNameWithSuffix.vue";
import { SHOW_MIDDLE_NAME, SHOW_BILLING_INFORMATION } from "modules/rems/remsFeatureFlags";

const props = defineProps({
  remsId: { type: String, default: null },
  // Held back until the panel is actually on screen — the dialog that preceded this loaded on open, and
  // a pane that is collapsed or on a request with no submission should not fetch either.
  active: { type: Boolean, default: true }
});

const fmt = useDateFormat();
const { referralSourceLabel } = useRemsMeta();

const view = ref(null);
const loading = ref(false);
const errorMsg = ref("");

const payload = computed(() => view.value?.payload || {});
const isIndividual = computed(() => view.value?.entityType === "individual");
const isBusiness = computed(() => isBusinessEntityType(view.value?.entityType));
const isGovernment = computed(() => view.value?.entityType === "government");

// A row whose answer is an email address: it gets the copy button.
const isEmailRow = (r) => /email/i.test(r.label);

const val = (v) => (v == null || String(v).trim() === "" ? "—" : v);

// The client's name, whichever shape the payload is in: the two parts a person gave, or the single entity
// name a company gave.
const clientName = computed(() => {
  const p = payload.value;
  // Surname first — "Smith John" — the order every REMS list reads a client in, and the one the server
  // now files them under.
  const joined = [p.clientLastName, p.clientFirstName]
    .filter((v) => v != null && String(v).trim() !== "")
    .map((v) => String(v).trim())
    .join(" ");
  return {
    name: joined || String(p.clientName ?? "").trim(),
    suffix: view.value?.clientNameSuffix || p.clientSuffix || ""
  };
});

// Calendar dates read MM/DD/YYYY and are never timezone-shifted — see formatDateOnly.
const dateOnly = formatDateOnly;

// When the answers came in and whose intake they are: this request's own, on file from an earlier request,
// or not in yet while the form is out with the client.
const receivedNote = computed(() => {
  const v = view.value;
  if (!v) return "";
  if (!v.submitted) {
    return v.lastSavedOnUtc
      ? `Not submitted yet · last saved ${fmt.formatDateTime(v.lastSavedOnUtc)}`
      : "Not submitted yet";
  }
  const via = v.onFileFrom?.remsNumber ? ` via ${v.onFileFrom.remsNumber}` : "";
  const by = v.completedBy ? ` by ${v.completedBy}` : "";
  return `Submitted ${v.submittedOnUtc ? fmt.formatDateTime(v.submittedOnUtc) : ""}${via}${by}`;
});

const groups = computed(() => {
  const p = payload.value;
  const result = [];

  // Contact — the name as the client was asked for it.
  const contact = isIndividual.value
    ? [
      { label: "First Name", value: val(p.clientFirstName ?? p.clientName) },
      ...(SHOW_MIDDLE_NAME ? [{ label: "Middle Name", value: val(p.clientMiddleName) }] : []),
      { label: "Last Name", value: val(p.clientLastName) },
      { label: "Suffix", value: val(p.clientSuffix) }
    ]
    : [{ label: "Client/Entity Name", value: val(p.clientName) }];
  contact.push(
    { label: "Email (locked)", value: val(view.value?.lockedEmail || p.email) },
    { label: "Phone Number", value: val(formatPhone(p.mobileNumber)) },
    { label: "Referral Source", value: referralSourceLabel(p.referralSource) },
    { label: "Referral Details", value: val(p.referralSourceDetail) }
  );
  if (isIndividual.value) {
    // Retired from the form — the name box asks for a generational suffix now, not a courtesy title —
    // and rendered for the same reason the spouse rows below are.
    if (p.clientPrefix) contact.push({ label: "Prefix", value: p.clientPrefix });
    // Retired from the form — the spouse is a contact now, and shows under Contacts.
    if (p.spouseName) contact.push({ label: "Spouse Name", value: p.spouseName });
    if (p.spouseEmail) contact.push({ label: "Spouse Email Address", value: p.spouseEmail });
    if (p.spousePhone) contact.push({ label: "Spouse Phone", value: formatPhone(p.spousePhone) });
  }
  if (isBusiness.value) contact.push({ label: "EIN", value: val(p.ein) });
  result.push({ title: "Contact", icon: "o_person", kind: "fields", rows: contact });

  // Addresses — each stored in its own right — with the person each invoice is addressed to beside the
  // place it goes to, which is where the form asks it: those are two halves of one answer.
  const roles = normalizeRoles(p.roles);
  // Addresses.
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

  // Billing — its own group, because it is its own answer: who each invoice is for, and where it goes.
  // Numbered only where they gave more than one — a "1" over a lone block answers a question nobody
  // asked — and in the order they gave them.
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

  // Spouse & more individuals — everyone else on this return, with how each one files and who pays for
  // them. Absent on a submission that named nobody, and on every submission sent before the card existed.
  const individuals = (p.additionalIndividuals || []).filter(additionalIndividualHasData);
  if (individuals.length) {
    result.push({
      title: "Spouse & More Individuals",
      icon: "o_family_restroom",
      kind: "individuals",
      rows: individuals.map(individualSummary)
    });
  }

  // The billing answers a submission gave under questions the form no longer asks: the two plain boxes that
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

  // Contract Details (Government / when any contract field present)
  const anyContract = [p.contractStartDate, p.contractEndDate, p.originalTerm, p.renewalTerms, p.poStartDate, p.poEndDate]
    .some((x) => x != null && x !== "");
  if (isGovernment.value || anyContract) {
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

  // Contacts.
  const entityType = view.value?.entityType;
  const contactRows = roleDefsFor(entityType, answeredRoleKeys(roles))
    .filter((def) => roleHasAny(roles[def.key]))
    .map((def) => ({
      role: def.label,
      ...roleNameParts(roles[def.key]),
      email: roles[def.key]?.email,
      phone: roles[def.key]?.phone
    }));
  // Absent where the group is asked for none and the submission carries none — an individual, whose own
  // details are the Contact group and whose family has a group of its own.
  if (contactRows.length || roleDefsFor(entityType).length) {
    result.push({ title: "Contacts", icon: "o_groups", kind: "contacts", rows: contactRows });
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

  return result;
});

const load = async () => {
  if (!props.remsId || !props.active) return;
  loading.value = true;
  errorMsg.value = "";
  try {
    view.value = await remsApi.submission(props.remsId);
  } catch (err) {
    errorMsg.value = getApiErrorMessage(err);
    view.value = null;
  } finally {
    loading.value = false;
  }
};

watch(() => [props.remsId, props.active], load, { immediate: true });

// So the page can refresh the snapshot when a submission lands while it is open.
defineExpose({ reload: load });
</script>

<style scoped>
/* Amber rather than red: a corrected snapshot is not a problem, it is a fact worth noticing. */
.sfp-edited {
  background: #fff8e1;
  color: #6d4c00;
}
.submitted-group {
  margin-bottom: 18px;
}
.submitted-group__title {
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
.submitted-group__body {
  display: grid;
  /* auto-fit rather than a hard pair: this panel is 40% of the page and narrower still on a laptop, and
     two columns of that leave an email address wrapping over three lines. Under the minimum it drops to
     one column and every label keeps its value beside it. */
  grid-template-columns: repeat(auto-fit, minmax(190px, 1fr));
  gap: 10px 24px;
}
.submitted-billing {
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
.submitted-people { margin-top: 14px; }
.submitted-people__title {
  font-size: 12px;
  font-weight: 600;
  color: var(--ink-500, #5a6675);
  margin-bottom: 8px;
}
.submitted-people__grid {
  display: grid;
  /* Same auto-fit rule as the field grid, at a wider minimum: a card carries a whole email address on one
     line, and in this pane — 40% of the page — it will usually be the single column that rule falls to. */
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 10px;
}
.submitted-person {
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
