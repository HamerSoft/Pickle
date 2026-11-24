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

The built-in Cucumber Expression parameter types added by the numeric-types work in this group
(`{int}`, `{float}`, `{word}`, `{string}`, `{long}`, `{double}`, `{byte}`, and the anonymous `{}`)
cover primitives. A Unity project's step definitions commonly also need Unity value types such as
`Vector2`, `Vector3`, `Color`, and `Quaternion` - for example `Given the player moves to {vector3}`.

These have no sensible built-in regex/converter pair the way a primitive does. A `Vector3` step
argument needs a literal syntax decided first (for example `"(1, 2, 3)"` or `"1,2,3"`), and each
Unity type would need its own parsing convention. Unlike the built-ins that reuse the vendored
`CucumberExpressions` library's existing regex constants, this needs those conventions settled
before implementation.

## Open Questions

- Which Unity types are worth adding as built-in parameter types (`Vector2`, `Vector3`, `Color`,
  `Quaternion`, others)?
- What literal syntax should each type accept in a step - for example `(1, 2, 3)`, `1,2,3`, or a
  named form such as `Color` hex or named colours?
