import { remsApi } from "services/api";
import { keyedCache, USERS_CHANGED } from "composables/sessionCache";

// Who the COP people-pickers and filters offer, asked for once and shared by every screen.

const STAFF = "staff";
const load = keyedCache([USERS_CHANGED], (key) =>
  (key === STAFF ? remsApi.staff() : remsApi.admins(key.slice("role:".length) || undefined))
    .then((rows) => rows || []));

/** Every active user except Tenant Admins and Super Admins: [{ id, name, email }]. */
export const loadRemsStaff = () => load(STAFF);

/** The holders of `role`; with no role, the tenant's Admins and Super Admins. */
export const loadRemsAdmins = (role = "") => load(`role:${role}`);
