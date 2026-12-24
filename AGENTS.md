# Working on this project

These rules apply to every agent, including one that received its task from another agent. If you delegate, put the rules that matter in the brief.

## Tests

- While you work, run the tests for what you changed.
- Run the full suite once, at the end. Do not repeat it on a commit where it already passed.
- Check as much as you need to when the user's saved data is at risk, such as a database migration, or when a bug is hard to reproduce.

## Scope

- Do what was asked. If you find another bug or a possible improvement, leave it alone and list it in your final report. The user decides.

## Windows app screens

After adding a screen or changing how one looks or works:

1. As soon as it works and the tests for the change pass, give the user a first version to try. Do not wait for the critique, and say that the screens are not reviewed yet. If their saved data could be at risk, finish those checks first.
2. While they try it, have an agent that did not work on it critique the running app.
3. Fix what the critique found, in two rounds at most.
4. Show the user screenshots. Passing tests do not prove that a screen is clear or pleasant to use.

## Progress updates

On long work, tell the user:

- at the start, your plan in one or two sentences;
- in a sentence, each time you finish a major part or change the plan;
- at the end, what was done, what was checked, and what was not.
