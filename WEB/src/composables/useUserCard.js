import { userApi } from "services/api";
import { keyedCache, USERS_CHANGED } from "composables/sessionCache";

// One request per user for the session: the same few people are hovered again and again.
export const loadUserCard = keyedCache([USERS_CHANGED], (id) => userApi.card(id));
