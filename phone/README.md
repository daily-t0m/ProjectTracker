# Phone page

A small private page that passes your running jobs from Project Tracker to a widget on your phone. It is free on Cloudflare Workers and belongs to your own account.

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/daily-t0m/ProjectTracker/tree/main/phone)

1. Press the button, sign in to Cloudflare and connect GitHub when it asks. Cloudflare makes a copy of this folder as a repo of yours. You can make that repo private.
2. Keep the names it suggests and press **Deploy**. Copy the address it gives you. It ends in `workers.dev`.
3. In Project Tracker, open **Settings > Phone widget**, paste the address and press **Start sending**.
4. Press **Copy widget link**. That link is what a widget reads.

**What is sent:** project, job and step names, and times. No files, notes, folders or keys.

**Who can see it:** anyone who has the widget link, and nobody without it. The link can't be used to change the list. The first app that sends something owns the page, and no other can write to it.

**How often:** when something changes, at most every 100 seconds, and every 10 minutes anyway. That stays under the free limit of 1,000 saves a day.

**Stop and delete the list** in Settings removes the list from the page. To remove everything, delete the Worker in Cloudflare.

`node test.mjs` checks the page's rules.
