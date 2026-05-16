# Tag Voting & Power User System

## Overview

A community-driven tag moderation system with user power levels, tag voting, and configurable visibility thresholds.

---

## Core Concepts

### Tag Sources

| Source                    | Visibility                            | Votable | Editable                    |
|---------------------------|---------------------------------------|---------|-----------------------------|
| API Import (external providers)   | Always visible (unless hidden by mod) | Yes     | No (can hide)               |
| User Submitted            | Requires approval threshold           | Yes     | By submitter until approved |

### User Power System

Users have a **power level** (numeric value) that unlocks capabilities at certain thresholds.

| Role              | Power Level | Capabilities                                         |
|-------------------|-------------|------------------------------------------------------|
| User              | 0           | Vote on tags, see own submitted tags                 |
| Power User (Low)  | 10+         | Submit tags (start at negative score, need approval) |
| Power User (Mid)  | 50+         | Submit tags auto-approved, votes count more          |
| Power User (High) | 100+        | Approaching mod capabilities                         |
| Mod               | N/A (role)  | All tag operations, review queue, hide API tags      |
| Admin             | N/A (role)  | Everything + manage power levels + system config     |

**Power Level Assignment**:

- **Phase 1**: Manually assigned by Admin
- **Future**: Earned through:
  - Accurate ratings (compared to community average)
  - Positive comments (upvoted by others)
  - Correct tag votes (tags they voted + on get approved, tags they voted - on get rejected)

**Power Level Promotion Notifications**:

- At certain thresholds, system notifies mods/admins
- Mod/admin must approve granting additional permissions
- Prevents abuse from users gaming the power system

---

## Tag Voting Mechanics

### Vote Rules

- One vote per user per tag (per manga)
- Users can change their vote (+1 → -1 or vice versa)
- Users can remove their vote
- Vote weight may vary by power level:
  - Regular user: ±1
  - Power user: ±2 (configurable)
  - Mod: ±5 (configurable)

### Tag Score Calculation

```
tag_score = SUM(vote_weight * vote_direction)
```

### Visibility Thresholds

Tags become visible when `tag_score >= visibility_threshold`.

**Threshold Hierarchy** (most specific wins):

1. **Per-tag threshold**: Override for specific tag (e.g., "controversial_tag" needs score ≥ 20)
2. **Per-category threshold**: Override for tag category (e.g., all "female:" tags need score ≥ 5)
3. **Global default threshold**: Fallback (e.g., 0)

**Example Configuration**:

```json
{
  "defaultThreshold": 0,
  "categoryThresholds": {
    "female": 5,
    "male": 5,
    "series": 3,
    "artist": 2
  },
  "tagThresholds": {
    "controversial_tag_id": 20
  }
}
```

### New Tag Starting Score

| Submitter      | Starting Score | Approval Needed                             |
|----------------|----------------|---------------------------------------------|
| Regular User   | Cannot submit  | N/A                                         |
| Low Power User | -10            | Yes (10 mod votes or 20 power user votes)   |
| Mid Power User | 0              | Auto-approved (visible immediately)         |
| Mod/Admin      | 0              | Auto-approved (notifies other mods)         |

---

## Tag Aliasing & Deduplication

### Problem

Multiple API sources return similar tags:

- "school girl" vs "schoolgirl" vs "school_girl"
- "big breasts" vs "large breasts" vs "huge breasts"

### Solution: Tag Aliases

**Canonical Tag**: The "official" version shown to users
**Alias Tags**: Hidden variants that map to canonical

| Canonical     | Aliases                   |
|---------------|---------------------------|
| schoolgirl    | school girl, school_girl  |
| large breasts | big breasts, huge breasts |

### Search Behavior

- Searching "schoolgirl" matches manga with ANY alias
- Searching "school girl" also matches manga with ANY alias
- Only the canonical tag is displayed in UI

### Hiding API Tags

- Mods can mark API tags as "hidden"
- Hidden tags:
  - Not displayed in UI
  - Still stored in database
  - Can be used for alias matching
  - Can be restored later
- Use case: Hide duplicates, keep for future tag consolidation feature

---

## Tag Visibility Rules

### Who Sees What

| Tag State                  | User                      | Power User                | Mod/Admin           |
|----------------------------|---------------------------|---------------------------|---------------------|
| API tag (visible)          | ✓                         | ✓                         | ✓                   |
| API tag (hidden)           | ✗                         | ✗                         | ✓ (with indicator)  |
| User tag (above threshold) | ✓                         | ✓                         | ✓                   |
| User tag (below threshold) | Only if they submitted it | Only if they submitted it | ✓ (with score)      |
| User tag (pending)         | Only if they submitted it | Only if they submitted it | ✓ (in review queue) |

### Search Behavior

- By default, only visible tags are searchable
- Hidden/pending tags NOT included in search results
- Future: Option to include pending tags in search (for mods)

---

## Tag Cleanup & Moderation

### Semi-Automatic Cleanup

Tags with very low scores (e.g., < -20) enter cleanup queue:

1. System flags tag for review
2. Shows in mod dashboard: "Tags pending cleanup"
3. Mod can:
   - **Confirm delete**: Remove tag permanently
   - **Reject cleanup**: Reset score to threshold (give it another chance)
   - **Bulk approve**: Quick "delete all" for obvious spam

### Review Queue (Mod Dashboard)

- Pending tags awaiting approval
- Tags flagged for cleanup
- Recently auto-approved tags (for audit)
- Power user promotion requests

---

## Notifications

### Mod/Admin Notifications

| Event                                  | Notified |
|----------------------------------------|----------|
| New tag submitted by power user        | All mods |
| Tag auto-approved (by high power user) | All mods |
| Tag flagged for cleanup                | All mods |
| User reaches power threshold           | Admins   |
| Suspicious voting pattern detected     | Admins   |

### User Notifications

| Event                           | Notified  |
|---------------------------------|-----------|
| Your submitted tag was approved | Submitter |
| Your submitted tag was rejected | Submitter |
| Your power level increased      | User      |
| You unlocked new permissions    | User      |

---

## Data Model Changes

### New Tables

```
UserPower
- UserId (FK)
- PowerLevel (int)
- LastPromotionDate
- PromotionApprovedBy (FK, nullable)

TagVote
- TagVoteId (PK)
- MangaId (FK)
- TagId (FK)
- UserId (FK)
- VoteDirection (+1 or -1)
- VoteWeight (based on power at time of vote)
- CreatedAt
- UpdatedAt

UserTag (user-submitted tags)
- UserTagId (PK)
- MangaId (FK)
- TagName
- TagCategory (female, male, series, etc.)
- SubmittedByUserId (FK)
- Score (calculated from votes)
- Status (pending, approved, rejected, hidden)
- CreatedAt
- ApprovedAt
- ApprovedByUserId (FK, nullable)

TagAlias
- AliasId (PK)
- CanonicalTagId (FK)
- AliasName
- Source (api_import, manual)

TagThreshold
- ThresholdId (PK)
- Scope (global, category, tag)
- ScopeValue (null for global, category name, or tag ID)
- Threshold (int)

HiddenApiTag
- HiddenTagId (PK)
- MangaId (FK)
- TagId (FK)
- HiddenByUserId (FK)
- HiddenAt
- Reason (nullable)

ModNotification
- NotificationId (PK)
- Type (tag_submitted, tag_approved, cleanup_needed, promotion_request)
- ReferenceId (tag ID, user ID, etc.)
- Message
- CreatedAt
- ReadByUserId (FK, nullable)
- ReadAt (nullable)
```

### Modified Tables

```
User
+ PowerLevel (int, default 0) -- or separate UserPower table

Tag (existing)
+ IsHidden (bool, default false)
+ CanonicalTagId (FK, nullable) -- for aliases
```

---

## API Endpoints

### Tag Voting

- `POST /api/manga/{id}/tags/{tagId}/vote` - Vote on a tag (+1, -1, or 0 to remove)
- `GET /api/manga/{id}/tags/{tagId}/votes` - Get vote summary

### Tag Submission

- `POST /api/manga/{id}/tags` - Submit new tag (power users+)
- `GET /api/manga/{id}/tags/pending` - Get pending tags (mods see all, users see own)

### Tag Moderation

- `GET /api/mod/tags/pending` - Review queue
- `POST /api/mod/tags/{id}/approve` - Approve tag
- `POST /api/mod/tags/{id}/reject` - Reject tag
- `POST /api/mod/tags/{id}/hide` - Hide API tag
- `POST /api/mod/tags/{id}/unhide` - Unhide tag
- `GET /api/mod/tags/cleanup` - Tags pending cleanup
- `POST /api/mod/tags/cleanup/bulk` - Bulk cleanup action

### Tag Aliases

- `GET /api/admin/tags/aliases` - List all aliases
- `POST /api/admin/tags/aliases` - Create alias
- `DELETE /api/admin/tags/aliases/{id}` - Remove alias

### Thresholds

- `GET /api/admin/tags/thresholds` - Get all thresholds
- `PUT /api/admin/tags/thresholds` - Update thresholds

### Power Management

- `GET /api/admin/users/power` - List users with power levels
- `PUT /api/admin/users/{id}/power` - Set user power level
- `GET /api/admin/users/promotions` - Pending promotion approvals
- `POST /api/admin/users/{id}/promote` - Approve promotion

---

## UI Components

### MangaDetail Page

- Tag list with vote buttons (+/-)
- User's current vote highlighted
- Score shown to mods
- "Add Tag" button (for power users+)
- Hidden tags shown to mods with indicator

### Tag Submission Dialog

- Tag name input
- Category selector (female, male, series, etc.)
- Preview of similar existing tags (to avoid duplicates)

### Mod Dashboard - Tag Review

- Pending tags queue with approve/reject buttons
- Cleanup queue with delete/keep buttons
- Recently approved tags audit log
- Bulk action support

### Admin Settings - Tag Thresholds

- Global threshold slider
- Category threshold overrides
- Per-tag threshold overrides (searchable)

### Admin Settings - Power Users

- User list with power levels
- Promotion request queue
- Manual power adjustment

---

## Implementation Phases

### Phase 1: Foundation

- [ ] UserPower table and basic power level assignment
- [ ] TagVote table and voting API
- [ ] Basic vote UI on MangaDetail
- [ ] Score calculation

### Phase 2: User Tags

- [ ] UserTag table
- [ ] Tag submission API and UI
- [ ] Pending tag visibility rules
- [ ] Basic mod approval queue

### Phase 3: Thresholds & Visibility

- [ ] TagThreshold table
- [ ] Threshold hierarchy logic
- [ ] Admin threshold configuration UI
- [ ] Search filtering by visibility

### Phase 4: Aliases & Deduplication

- [ ] TagAlias table
- [ ] Alias matching in search
- [ ] Hide API tag functionality
- [ ] Canonical tag display

### Phase 5: Moderation Tools

- [ ] Full mod dashboard
- [ ] Cleanup queue
- [ ] Notification system
- [ ] Bulk actions

### Phase 6: Power Progression (Future)

- [ ] Automatic power gain from activity
- [ ] Promotion thresholds and notifications
- [ ] Vote weight by power level
- [ ] Abuse detection

---

## Open Questions

1. Should votes be public (users can see who voted what) or private?
2. Should there be a cooldown on changing votes to prevent manipulation?
3. Should mods be able to lock a tag (prevent further voting)?
4. Should there be tag "champions" - users who submitted popular tags get bonus power?

---

## Related Features (Future)

- **Tag Consolidation**: Scan all manga and merge similar tags automatically
- **Tag Suggestions**: AI-powered tag suggestions based on manga content
- **Tag Statistics**: Analytics on most voted, most controversial tags
- **Tag Following**: Users can follow tags and get notified of new manga

---

*Created: 2026-02-01*
*Status: Planning*
