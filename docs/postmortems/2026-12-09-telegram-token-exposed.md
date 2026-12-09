# Postmortem: Telegram bot token exposed during setup

- **Date:** 2026-12-09
- **Severity:** SEV-4 (low). Credential exposure with very small blast radius.
- **Status:** Mitigation steps listed below. Confirm the revoke before closing.

## Summary
While setting up alert notifications, I pasted a full Telegram bot token into an AI-assistant chat
session while debugging a malformed `curl` command. The token was spotted immediately and the
decision was to revoke it. While fixing the server `.env`, I also found my earlier setup commands
had left **duplicate and wrong** `TELEGRAM_*` lines in it, some containing fragments of the token.

## Impact
- The token could be used by anyone who saw the chat to control the bot (send messages as it,
  read messages sent to it). The bot has no access to anything else: no infrastructure, no data.
- No evidence of misuse.
- Alerts would still have worked but with unpredictable behaviour: the server's `.env` had four
  token lines and four chat-id lines, three of the chat-id lines wrong.

## Timeline
| Step | What happened |
|---|---|
| 1 | Created the bot with BotFather and ran a `curl` to read its updates |
| 2 | The command was pasted across two lines, so it printed nothing. In asking for help I pasted the real token |
| 3 | The exposure was flagged right away; advice was to revoke the token in BotFather and generate a new one |
| 4 | `getUpdates` returned an empty result until I pressed Start in the bot's own chat (the first attempt had been in BotFather's chat) |
| 5 | Saving the credentials with `cat >> .env` several times left duplicate keys, and earlier wrong values, in the server's `.env` |
| 6 | Cleaned the file with `sed -i '/^TELEGRAM_/d'` and re-added each key exactly once; verified counts without printing values |
| 7 | Test alert and a real `TargetDown` alert arrived in Telegram |

## Root causes
1. **Secret in the command line and in chat.** I typed a token directly into a command and then pasted the whole
   command while troubleshooting.
2. **Appending to a config file is not idempotent.** `>>` adds a line on every run, so a retry creates duplicates.
3. **Hand-assembled long commands** break easily (the line wrap), which is what triggered the paste.

## What went well
- The exposure was recognised immediately, not later.
- The blast radius was small by design: the bot token grants nothing beyond that one bot.
- Secrets stay out of git: the Alertmanager config is a template filled from the server's `.env` at start-up.
- I verified the fixed `.env` with counts (`grep -c`) rather than printing secrets.

## Action items
| Action | Type | Status |
|---|---|---|
| Revoke the exposed token with BotFather `/revoke` and use the new one only | Mitigate | **Confirm done** |
| Remove the duplicate and wrong `TELEGRAM_*` lines from the server `.env` | Mitigate | Done |
| Read secrets with `read -s` instead of typing them into commands | Prevent | Done (practice) |
| Update config with "delete the key, then append" so retries are idempotent | Prevent | Done (practice) |
| Never paste secrets into chats or tickets; redact before sharing logs | Process | Ongoing |
| Add secret scanning to the repository (GitHub secret scanning / `gitleaks` in CI) | Detect | Open |

## Lessons
- Treat anything pasted into a chat, ticket or screenshot as published, and rotate it.
- Make secret entry interactive (`read -s`) so it never lands in shell history or on screen.
- Design for a small blast radius: a credential that can do little is a smaller incident when it leaks.
- Make setup steps idempotent; retries are inevitable.
