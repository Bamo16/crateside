# 0134 - Ultimate Guitar is not read

- Status: Accepted
- Date: 2026-12-30
- Amends [ADR 0076](0076-crateside-rules-first-and-the-person-is-the-judge-of-the-rest.md) and
  [ADR 0096](0096-the-page-lookup-is-part-of-the-evidence-run-and-keeps-what-it-passed-over.md):
  the page lookup covers Hooktheory and Musicnotes.

## Context

Ultimate Guitar's terms of use (5.4, 5.5) do not allow automated reading or caching of its pages,
and its robots.txt disallows `/search.php`, which the lookup requested for every song. Its keys were
shown as evidence and never counted.

## Decision

- crateside requests nothing from ultimate-guitar.com.
- The judge's instructions forbid opening its pages or using search summaries of them, its session
  denies `WebFetch` on the domain, and the work order leaves out recorded pages from it.
- What the ledger and `sources.json` already hold stays as recorded and still displays. A recorded
  lookup that names the site is neither out of date nor tried again for it.

No verdict, confidence or basis changes, since none counted the site.
