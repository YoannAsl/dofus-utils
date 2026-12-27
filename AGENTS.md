# Working on this project

These rules apply to every agent, including one that received its task from another agent. If you delegate, put the rules that matter in the brief.

## Tests

- While you work, run the tests for what you changed.
- Run the full suite once, before the work is merged. For a feature, that is after the user has tried the first version. Do not repeat it on a commit where it already passed.
- Check as much as you need to when the user's saved data is at risk, such as a database migration, or when a bug is hard to reproduce.

## Scope

- Do what was asked. If you find another bug or a possible improvement, leave it alone and list it in your final report. The user decides.

## Features

1. Build the smallest version that works, run only the tests for what you changed, commit and stop.
2. Give it to the user to try, and say that it has not been reviewed yet.
3. Do the critique, the polish and the full suite after their feedback.

If the user's saved data could be at risk, finish those safety checks before they try it.

## Windows app screens

Apple's Human Interface Guidelines are the reference for designing, changing and critiquing a screen.

- Apply the principles, but keep the app native to Windows: its theme, its controls and its shared styles. Do not imitate macOS.
- In a critique, name the guideline behind each finding.
- The site needs JavaScript. Read a page as JSON instead: `https://developer.apple.com/tutorials/data/design/human-interface-guidelines/<page>.json`, for example `layout`, `writing` or `lists-and-tables`.

To look at a screen, use the screenshot tool described in `windows/README.md`. Do not write your own.

After the user's feedback on a screen you added or changed:

1. Have an agent that did not work on it critique the running app.
2. Fix what the critique found, in two rounds at most.
3. Show the user screenshots. Passing tests do not prove that a screen is clear or pleasant to use.

## Progress updates

On long work, tell the user:

- at the start, your plan in one or two sentences;
- in a sentence, each time you finish a major part or change the plan;
- at the end, what was done, what was checked, and what was not.
