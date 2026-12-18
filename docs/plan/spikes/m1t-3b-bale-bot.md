# Spike M1T step T.3b: the Bale Bot API for the platform bot

- **Date:** 2026-12-18
- **Question:** Does Bale's Bot API support what the verification part of the platform bot needs (ADR 0018, ADR 0021 point 2, R-0021 FR-15), with the Telegram-shaped client of ADR 0018: webhook with a secret, deep-link `start` parameter, own-contact sharing with the sharer's user ID, buttons and callbacks, edit and delete, files, rate limits?
- **Method:** Bale's reference (https://docs.bale.ai/, updated 25 Azar 1405, and https://docs.bale.ai/links), then a live test bot driven by `build/tools/BaleProbe.cs` (long polling; the token is read from a file outside the repository). Samples under `tests/` are synthetic copies of the recorded shapes (no real names, numbers or IDs).
- **Result:** Yes, with a secret path segment instead of a secret header. ADR 0018 stands; its "header where the provider supports it" is the path for Bale.

## From the reference

| Question | Bale's reference | Effect on the design |
| --- | --- | --- |
| Base URLs | `https://tapi.bale.ai/bot<token>/<method>`; files at `https://tapi.bale.ai/file/bot<token>/<file_path>` (valid one hour); JSON, form or query parameters; answers `ok`, `result`, `error_code`, `description`, `parameters.retry_after` | Telegram-shaped client with a different base URL works (ADR 0018) |
| Webhook secret | `setWebhook` documents `url` only (ports 443 and 88); no `secret_token`, no secret header, no `allowed_updates`, `drop_pending_updates` or `max_connections` | The secret is a path segment: `POST /api/buildinghub/v1/messengers/bale/updates/{secret}`, compared in constant time (ADR 0018 allows this) |
| Polling | `getUpdates` with `offset`, `limit` (1–100), `timeout`; the last 2000 updates kept for 24 hours | Polling for the container profile and development; de-duplication by update ID still needed |
| Update | `update_id`, and at most one of `message`, `edited_message`, `callback_query`, `pre_checkout_query` | Neutral model covers messages, contacts and callbacks |
| Contact | `phone_number`, `first_name`, `last_name`, `user_id` (optional) | Own contact: `contact.user_id == from.id`; absent or different is `messaging.contact_not_own` (R-0021 AC-2) |
| Phone format | Not documented | Normalised to the international form the accounts use; checked live |
| Deep link | `https://ble.ir/<bot>?start=<param>` sends the text `/start <param>`; length and characters not documented | The link carries only the building route as a greeting hint (ADR 0021 point 4); routes are short, lower case ASCII |
| Reply keyboard | `keyboard` of `KeyboardButton` (`text`, `request_contact`, `request_location`, `web_app`, `style`); `ReplyKeyboardRemove` | Contact button available |
| Inline buttons | `callback_data` 1–64 bytes, `url`, `copy_text`; `answerCallbackQuery` must be called; older clients lack callbacks | Callback data carries a short opaque key; accept and decline also work by numbered reply when callbacks are missing |
| Edit and delete | `editMessageText`, `editMessageReplyMarkup`; `deleteMessage` within 48 hours | Capabilities declared; not needed for verification |
| Formatting | No `parse_mode`; all text is read as Bale's Markdown | See the live check |
| Files | `getFile` downloads up to 20 MB; uploads up to 50 MB (photos 10 MB) | Not needed in T.3b |
| Rate limits | An "interactive" quota that depends on users' activity, no numbers; `retry_after` on refusal | The outbox honours `retry_after` and sends one message per chat at a time |
| Chats | `private`, `group`, `channel` | Only private chats are answered (R-0021 NFR-2) |

## Live check (2026-12-18)

Test bot on Bale, long polling, the owner's phone. 15 updates recorded; the raw log was deleted after the spike.

| Check | Observed | Effect on the design |
| --- | --- | --- |
| Own contact with the contact button | `contact.user_id` equals `from.id` (both times); `first_name` only, no `last_name` | Verification requires `user_id` present and equal to `from.id`; the bot asks for the last name |
| Phone number shape | 12 digits, `98` then `9…`, no `+` | Normalised to `+98…` before matching; anything not an Iranian mobile after normalisation is refused |
| Someone else's contact | Bale's attachment menu offers no contact sharing, so it could not be sent from the client | The refusal (`messaging.contact_not_own`) stays and is tested with a forged update; a forwarded or API-sent contact cannot pass because its `user_id` is absent or another user's |
| Deep link `start` | Sent as `/start <param>` with a `bot_command` entity of length 6; 165 characters arrived whole; the parameter is URL-decoded (`%2F` became `/`, Persian arrived as Persian); a link opened again sends `/start` again | The parameter is untrusted text: only a route-shaped value is used, as a greeting hint |
| Callbacks | `id`, `from`, `message`, `data`, and an undocumented `chat_instance`; `answerCallbackQuery` and `editMessageText` succeed, also on an edited message | Inline accept and decline buttons; the callback ID is the idempotency key |
| Delete | The bot deleted its own message and an incoming message in a private chat | As documented |
| Files | A photo arrives with both `photo` and `document` set, same `file_id`; `file_unique_id` is empty in updates (filled by `getFile`); downloads match `file_size` | De-duplicate files by `file_id`, not `file_unique_id` (M4B) |
| Unstarted chat | `403 Forbidden: bot can't initiate conversation with a user` | The outbox marks such messages failed without retry |
| `setWebhook` with `secret_token`, `allowed_updates`, `drop_pending_updates`, `max_connections` | Accepted (`ok: true`); `getWebhookInfo` returns `url`, `has_custom_certificate`, `pending_update_count`; `getUpdates` while a webhook is set returns an empty list instead of Telegram's 409 | Not proof that a secret header is sent: the secret stays in the path. Polling and a webhook are never active together, and switching calls `deleteWebhook` |
| Formatting | `*x*` with spaces around is bold, `_x_` italic, `[t](url)` a link; markers inside words (`a_b_c`, `1*2*3`) stay as typed; a backslash does not escape (`\*esc\*` is shown with its backslashes) | Values entered by people (names, building names) cannot be escaped, so the adapter breaks link and instant-view syntax in inserted values with a zero-width space (`](` and three backticks); bold and italic in a name stay a cosmetic effect only |
| Errors | HTTP status equals `error_code` (401 bad token, 403, 404 with "Bad Request: message not found") | The client maps `error_code` and `retry_after` |
