@broad-coverage
Feature: Broad end-to-end coverage

  Background:
    Given the broad-coverage context is reset

  @quest
  Scenario: Completing a quest exercises tables, doc strings, DI, and eventually
    Given the quest log contains:
      | item   | quantity |
      | Potion | 2        |
      | Sword  | 1        |
    And the quest briefing is:
      """
      Defeat the dragon guarding the north pass,
      then return to the village elder for your reward.
      """
    When the quest is primed
    Then eventually the quest is marked complete within 3 seconds
    And the quest log has 2 entries
    And the quest briefing mentions "dragon"
    And the recorded test tags include "broad-coverage" and "quest"

  @cleanup-check
  Scenario: The before/after scenario hooks ran exactly once per scenario
    Then the broad-coverage before-hook has run 2 times
    And the broad-coverage after-hook has run 1 time
