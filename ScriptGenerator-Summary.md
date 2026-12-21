# ScriptGenerator: Work Item Simulation Logic

This document describes the logic used in the `ScriptGenerator` module to generate work items and simulate realistic team activity over multiple sprints. The original implementation targets Azure DevOps but the concepts are platform-agnostic.

## Purpose

Generate realistic project management data that simulates:
- A product backlog with items in various states
- Sprint-based work with planning, daily activities, and completion
- Team velocity and burndown patterns
- Refinement/grooming workflows

This is useful for demos, training, testing, and populating sample data.

---

## Core Entities

### Work Item (PBI / User Story)
Represents a backlog item (Product Backlog Item, User Story, Issue, etc.)

| Property | Description |
|----------|-------------|
| ID | Unique identifier |
| Title | Randomly generated title |
| State | Current workflow state |
| Effort | Fibonacci estimate (1, 2, 3, 5, 8, 13, 21) |
| Iteration | Which sprint it belongs to |
| Children | List of child tasks |

### Task
A child work item representing a unit of work

| Property | Description |
|----------|-------------|
| ID | Unique identifier |
| Title | Description of the task |
| State | Current state (New, In Progress, Done) |
| RemainingWork | Hours remaining (1, 2, 3, 4, 5, 6, 8, 12) |
| Parent | Reference to parent work item |

### Sprint Configuration

| Parameter | Value used by `createfromgenerator` | Description |
|-----------|---------------|-------------|
| SprintDuration | 14 days | Two-week sprints, starting on a Monday |
| InitialBacklogCount | 30 | Items created two weeks before sprint 1 |
| NewPbiCount | 6 | New items arriving during each sprint |
| RefinedPbiCountMeeting1 | 6 | Most items taken into refinement per sprint |
| RefinedPbiCountMeeting2 | 5 | Most items made ready per sprint |
| SprintPbiCount | 5 | Sprint size, give or take one |
| TasksPerPbi | 3 | Tasks created per item at planning |
| TeamMemberCount | 3 | Number of team members |
| DailyHoursPerMember | 4 | Most hours per person per day |

The team is sized so that it usually finishes most of a sprint but not all of it, and intake is a little higher than throughput so the backlog grows slowly.

### Action
A timestamped operation representing a change to the system

| Property | Description |
|----------|-------------|
| ActionType | Create or Update |
| WorkItemType | PBI or Task |
| Timestamp | When the action occurs (day + hour + minute offset) |
| Fields | Key-value pairs of fields to set |

---

## Workflow States

### Scrum and Agile (no refinement states)
```
Scrum:  New → Approved → Committed → Done
Agile:  New → Active → Closed
```
These processes have no state for "in the sprint, not started", so sprint planning moves an item straight to the started state.

### Backlog refinement processes
```
Scrum with Backlog Refinement:
  New → Approved → Needs Refinement → Ready for Sprint → To Do → In Progress → Done

Agile with Backlog Refinement:
  New → Approved → Needs Refinement → Ready for Sprint → To Do → Active → Closed
```

- **To Do** means the item is in a sprint but nobody has started it. It is in the *Proposed* state category on purpose, so cycle time starts when work starts and not at sprint planning.
- The Scrum version hides stock Scrum's **Committed** and uses **In Progress** as the started state.
- An item that is considered and rejected goes to the existing **Removed** state. Only backlog items are removed, never one that has been pulled into a sprint.
- States only move forward. An unfinished item is never sent back to the backlog.

`addrefinementprocess` creates these processes, and brings one created by an older version up to date when run again (`BacklogRefinementStatePlan`).

---

## Simulation Flow

### Overall Process

```
Two weeks before sprint 1:
  Create the starting backlog, then run triage and both refinement
  meetings twice so sprint 1 has ready items to plan with

For each sprint:
  1. New items arrive on random weekdays
  2. Sprint planning (day 0)
  3. Triage (day 1)
  4. Refinement meeting 1 (day 2)
  5. Refinement meeting 2 (day 9)
  6. Daily work (days 1-4 and 7-11)
  7. Sprint end (day 11): unfinished items stay in progress and carry over
```

### Backlog order

Every item gets a backlog priority when it is created: creation order, nudged up or down by as much as ten places. Triage, refinement and planning all take items **from the top of the backlog**, and each step only tops up the next stage to a target size. The result is a graded backlog: ready items at the top, then items in refinement, then approved items, then new ones.

| Stage | Topped up to about |
|-------|--------------------|
| Approved | 2 x RefinedPbiCountMeeting1 |
| Needs Refinement | 2 x RefinedPbiCountMeeting2 |
| Ready for Sprint | 2 x SprintPbiCount |

### Triage (Day 1)

The product owner approves items from the top of the New items. About every other sprint one item from New or Approved is rejected and goes to Removed. A process without an Approved state of its own skips the approving.

### Refinement Meeting 1 (Day 2)

Takes approved items from the top of the backlog into refinement ("Needs Refinement").

### Refinement Meeting 2 (Day 9)

Finishes refining items from the top of the backlog: assigns a Fibonacci estimate and sets the state to "Ready for Sprint". Occasionally (15%) refinement shows an item is not worth doing and it is removed instead.

### Sprint Planning (Day 0)

1. Unfinished items from the previous sprint are carried over: the item and its unfinished tasks move to the new sprint and keep their state.
2. The rest of the sprint is filled from the top of the ready list. The sprint size is SprintPbiCount, give or take one.
3. Each selected item:
   - goes to "To Do" when the process has that state, otherwise straight to the started state
   - is assigned to the sprint and given a sprint-based backlog priority, which puts it above the rest of the backlog
   - gets its tasks, each with random remaining work (1, 2, 3, 4, 5, 6, 8, 12 hours)

### Daily Work

On each working day the team has a random number of hours, between zero and `team_members x hours_per_member`. The hours are split across the first one to three unfinished items in the sprint, so more than one item is usually in progress.

- An item moves to the started state on the day one of its tasks is first worked on. An item can sit in "To Do" for days.
- A task is marked done when its remaining work reaches zero.
- An item is marked done when all its tasks are done.

### Sprint End (Day 11)

- 20% chance: everything left in the sprint is finished on the last working day.
- Otherwise: nothing changes. Unfinished items stay as they are and are carried over at the next sprint planning.

### Action times

Every action for a work item is stamped later than the item's previous action: the first action of a day is at 9:00 and each further action that day is an hour later. Azure DevOps rejects a revision dated at or before the previous one.

---

## Timeline: 14-Day Sprint

| Day | Activities |
|-----|------------|
| 0 (Mon) | Sprint planning: carry over unfinished items, select new ones, create tasks |
| 1 (Tue) | Triage + daily work |
| 2 (Wed) | Refinement meeting 1 + daily work |
| 3 (Thu) | Daily work |
| 4 (Fri) | Daily work |
| 5-6 | Weekend (no activity) |
| 7 (Mon) | Daily work |
| 8 (Tue) | Daily work |
| 9 (Wed) | Refinement meeting 2 + daily work |
| 10 (Thu) | Daily work |
| 11 (Fri) | Daily work, sprint end |
| 12-13 | Weekend (no activity) |

New items arrive on random weekdays, days 0-4 and 7-10. Nothing is dated on a weekend.

---

## Calendar

Sprint 1 starts on a Monday chosen so that **the last sprint is the current sprint** and today falls between day 3 and day 9 of it (`SprintCalendar`). Steps dated after the moment the command runs are skipped, so the project ends the way a real one looks on any given day: some items in "To Do", some in progress, and a refined backlog behind them.

`--completedsprintsonly` gives the older behavior: every sprint ends before the current week and nothing is left in flight.

Every sprint is added to the sprint list of the project's default team and of each generated team. Without that the default team only has the six sprints the process ships with and a new team has none.

---

## Random Data Generation

### Effort Estimates (Fibonacci)
```
[1, 2, 3, 5, 8, 13, 21]
```

### Task Remaining Work (Hours)
```
[1, 2, 3, 4, 5, 6, 8, 12]
```

### Title Generation
Combine elements from word lists:
- Action words: "Implement", "Create", "Update", "Fix", "Refactor", etc.
- Subject words: Random nouns/concepts
- Ending phrases: "module", "feature", "component", etc.

---

## Multi-Team Support

`--teamcount N` (new projects only) creates Team 1 to Team N. Each team gets its own simulation run and its own backlog. The teams' areas are deliberately not uniform (`GeneratedTeamArea`):

| Team | Area setup |
|------|-----------|
| Team 1 | Area named after the team |
| Team 2 | Area `Checkout`, which is not named after the team |
| Team 3 | Area named after the team plus a child area `Platform`, with "include sub-areas" on. Every third item goes in the child area |
| Team 4+ | Same as Team 1 |

Tasks go in the same area as their parent.

---

## Output Formats

The original implementation supports:
1. **Direct API calls** - Create items immediately in the target system
2. **Script export** - Save actions to a file (Excel) for later execution
3. **Script-only mode** - Generate the action list without executing

---

## Adaptation Notes for GitHub

When porting to GitHub Issues/Projects:

| Azure DevOps Concept | GitHub Equivalent |
|---------------------|-------------------|
| Work Item | Issue |
| Product Backlog Item | Issue with label (e.g., "user-story") |
| Task | Issue with label (e.g., "task") or Checklist item |
| State | Issue state (open/closed) + Labels or Project columns |
| Iteration/Sprint | Milestone or Project iteration field |
| Area Path | Labels or Repository |
| Parent-Child Link | Task list in issue body, or sub-issues |
| Effort | Custom field in Projects, or label |
| Remaining Work | Custom field in Projects |

**Key Differences:**
- GitHub Issues don't have native parent-child relationships (use task lists or sub-issues)
- States are simpler (open/closed) - use labels or Project board columns for workflow states
- GitHub Projects (new) support custom fields for effort, iteration, etc.
- Consider using GitHub Projects board columns to represent workflow states

---

## Configuration Parameters Summary

```
Sprint:
  - duration_days: 14
  - initial_backlog: 30
  - new_items_per_sprint: 6
  - refined_meeting_1: 6
  - refined_meeting_2: 5
  - sprint_size: 5 (+/- 1)
  - tasks_per_item: 3

Team:
  - member_count: 3
  - hours_per_member_per_day: 4
  - max_daily_capacity: 12 hours
  - max_items_worked_per_day: 3

Chances:
  - triage_removal_per_sprint: 50%
  - refinement_removal_per_sprint: 15%
  - everything_done_at_sprint_end: 20%

Days:
  - sprint_planning: 0
  - triage: 1
  - refinement_1: 2
  - refinement_2: 9
  - work_days: [1, 2, 3, 4, 7, 8, 9, 10, 11]
```
