Feature: Wallet (EditMode smoke)

  Scenario: Adding money to an empty wallet updates the balance
    Given the wallet is empty
    When 5 gold is added
    Then the wallet contains 5 gold
