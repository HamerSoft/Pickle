---
title: Add Unity-specific Cucumber Expression parameter types
reporter: Ruben Hamers
labels:
    - group-2-parameter-types-and-table-conversion
priority: low
links:
    - type: relates-to
      card: add-more-built-in-cucumber-expression-parameter-types
---

## Behaviour

The built-in Cucumber Expression parameter types this package ships - the pre-existing `{int}`,
`{float}`, `{word}`, `{string}`, plus `{long}`, `{double}`, `{byte}`, and the anonymous `{}` added
by this group's work - cover primitives. A Unity project's step definitions commonly also need
Unity value types such as `Vector2`, `Vector3`, `Color`, and `Quaternion` - for example
`Given the player moves to {vector3}`.

Unlike a primitive, none of these has a sensible built-in regex/converter pair that would work for
every project without project code - there is no single literal syntax a Unity type's value should
be written as in a step (for example `"(1, 2, 3)"` vs `"1,2,3"` for a `Vector3`), and that choice is
project-specific. So this would not be a new built-in the way `{long}`/`{double}`/`{byte}` are;
it needs a project-supplied conversion via the existing `[ParameterType]`/`ParameterTypes.Register<T>`
mechanism (ADR 0015), with each Unity type's literal syntax decided and registered by the project
that needs it.

## Open Questions

- Which Unity types are worth documenting/providing example `[ParameterType]` registrations for
  (`Vector2`, `Vector3`, `Color`, `Quaternion`, others)?
- What literal syntax should each type accept in a step - for example `(1, 2, 3)`, `1,2,3`, or a
  named form such as `Color` hex or named colours?
