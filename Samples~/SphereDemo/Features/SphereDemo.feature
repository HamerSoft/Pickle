Feature: Button-driven sphere demo

  Scenario: Hitting the button spawns a sphere in an empty scene
    Given the scene is empty
    When I hit the button
    Then a sphere spawns in the scene

  Scenario: Hitting the button rotates an existing sphere
    Given a sphere is in the scene
    When I hit the button
    Then the sphere rotates to 90 degrees over 2 seconds
