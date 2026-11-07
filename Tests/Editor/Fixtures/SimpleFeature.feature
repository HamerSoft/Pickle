Feature: Inventory pickup

  Scenario: Pick up a gold coin
    Given the player is standing next to a gold coin
    When the player presses the interact button
    Then the coin is added to the player's inventory
