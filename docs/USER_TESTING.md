# User testing

Five real people (car owners or resellers) try Piston on their own. Watch, don't help: note where they hesitate.
Each session takes about 25 minutes. Fill one form per tester, then add every bug or confusion to the fix log.

## Before a session

1. Start the API with the laptop reachable on Wi-Fi: `dotnet run --project src/Piston.Api --launch-profile lan`
   (allow it through Windows Firewall when asked). Find the laptop's address with `ipconfig` (IPv4, e.g. 192.168.1.20).
2. Web testers: open `http://localhost:5090` on the laptop (`dotnet run --project src/Piston.Web --launch-profile http`).
3. Phone testers: install `publish/android/com.piston.app-Signed.apk`, open **Settings → API server address**, enter
   `http://<laptop address>:5080`, then close and reopen the app.
4. Each tester registers their **own** account. The demo account (`demo@piston.local`) is for showing a full history
   afterwards, not for the tasks.

## Tasks (read each one aloud, nothing more)

| # | Task | Success when |
|---|---|---|
| 1 | Create an account and sign in. | Dashboard is shown |
| 2 | Add your car (make, model, year, registration, current km). | Car appears in Vehicles |
| 3 | Record a fuel fill: today, the km on the meter, litres and price, full tank. | Shown in the Fuel tab |
| 4 | Record your last oil change with the oil and filter as parts and the workshop's labour. | Shown in the Service tab with the total |
| 5 | Add an insurance or token-tax expense. | Shown in Expenses and in the cost summary |
| 6 | Attach a photo of any receipt to the oil change. | Evidence label changes to "Document supported" |
| 7 | Find your fuel economy and cost per km. | Tester reads both numbers aloud |
| 8 | Make a mistake on purpose (type a lower odometer reading), then fix it. | Reading flagged, then corrected and unflagged |
| 9 | Share a vehicle passport with only the service history, open the link in a private browser window, then revoke it. | Link stops working after revoke |
| 10 | Ask the AI assistant "When was my last oil change?" | Answer cites the record |
| 11 | (Phone) Turn on airplane mode, add a fuel fill, turn it off again. | Fill syncs once, no duplicate |
| 12 | (Reseller) Record a sale price and find the profit. | Profit card shows the result |

## Feedback form (one per tester)

| Field | Answer |
|---|---|
| Tester (first name or initials) | |
| Owner or reseller? Car(s) | |
| Device (phone model / laptop browser) | |
| Date | |

| Task | Time (min) | Done alone? (yes / with a hint / no) | Where they got confused | Bug seen |
|---|---|---|---|---|
| 1 | | | | |
| 2 | | | | |
| 3 | | | | |
| 4 | | | | |
| 5 | | | | |
| 6 | | | | |
| 7 | | | | |
| 8 | | | | |
| 9 | | | | |
| 10 | | | | |
| 11 | | | | |
| 12 | | | | |

Closing questions:

1. Would you use this for your own car? Why or why not?
2. What was the most useful screen?
3. What was missing or annoying?
4. Would you trust a used car's passport from this app more than the seller's word? Why?
5. Score out of 5: ease of use ___ · usefulness ___ · trust in the numbers ___

## Fix log

| # | Found by (tester, task) | What happened | Severity (blocker / annoying / cosmetic) | Fix (commit) | Retested |
|---|---|---|---|---|---|
| 1 | Developer check, AI chat | Answers cited `[S1]` but the source chips were missing: the model put an invisible zero-width space in the citation | Annoying | `d2a959f` | Yes, 4 Dec 2026 |
| 2 | | | | | |
| 3 | | | | | |

## Summary (after all five)

- Average time for tasks 1–7:
- Tasks most testers needed a hint for:
- Changes made because of testing:
- What we would do next with more time:
