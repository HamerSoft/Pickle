Feature: Gold pickup

  Scenario Outline: Player picks up gold
    Given the player has <starting> gold
    When the player waits one frame
    Then the player's gold count is <starting>

    Examples:
      | starting |
      | 0        |
      | 5        |
