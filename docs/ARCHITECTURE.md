# Архитектура проекта «Объект-17: Затмение» (Sub-Zero Protocol)

Документ подготовлен для защиты экзаменационного проекта по дисциплине **«Объектно-ориентированное программирование»**.

## 1. Разделение слоёв (MVC / Clean Core)

Ядро игры (`src/Core/`) полностью изолировано от оконной графики и ввода (`src/Engine/`):
- **Model / Simulation (`src/Core/`)**: не использует `System.Windows.Forms` или `System.Drawing` — только чистый C# и собственный `Vec2`. Благодаря этому ядро легко портируется на Unity/Godot и покрывается автономными юнит-тестами (`tests/TestRunner.cs`).
- **View / Input / Audio (`src/Engine/`)**: `MainForm` опрашивает ввод и вызывает `GameWorld.Update(...)`, `GameRenderer` рисует текущее состояние + конус света (`Raycaster2D`), `SoundSynth` реагирует на события из `GameEventBus`.

## 2. Диаграмма классов (Ключевая иерархия и связи)

```mermaid
classDiagram
    class Entity {
        <<abstract>>
        +int Id
        +Vec2 Position
        +float Radius
        +float FacingAngle
        +bool IsAlive
    }

    class IDamageable {
        <<interface>>
        +float CurrentHp
        +float MaxHp
        +bool IsDestroyed
        +TakeDamage(DamageInfo)
    }

    class INoiseListener {
        <<interface>>
        +float HearingMultiplier
        +OnNoiseHeard(origin, radius, loudness, isQuietStep)
    }

    class ILightSensitive {
        <<interface>>
        +OnDirectLightExposure(dt, intensity, isFlareOrStrobe)
    }

    class IInteractable {
        <<interface>>
        +string PromptText
        +CanInteract(actor)
        +Interact(actor)
    }

    class BaseEnemy {
        <<abstract>>
        +EnemyTier Tier
        +EnemyKind Kind
        +StateMachine~BaseEnemy~ FSM
        +UpdateAI(dt)
        #ModifyIncomingDamage(DamageInfo) float
    }

    Entity <|-- Player
    Entity <|-- BaseEnemy
    IDamageable <|.. Player
    IDamageable <|.. BaseEnemy
    IDamageable <|.. DoorInteractable
    IInteractable <|.. DoorInteractable
    IInteractable <|.. LootCrateInteractable
    IInteractable <|.. GasValveInteractable
    IInteractable <|.. ElevatorConsoleInteractable

    BaseEnemy <|-- ShamblerEnemy
    BaseEnemy <|-- CrawlerEnemy
    BaseEnemy <|-- SporeCystEnemy
    BaseEnemy <|-- AcidSpitterEnemy
    BaseEnemy <|-- LurkerEnemy
    BaseEnemy <|-- AmalgamEnemy
    BaseEnemy <|-- SirenEnemy

    INoiseListener <|.. ShamblerEnemy
    INoiseListener <|.. CrawlerEnemy
    INoiseListener <|.. SporeCystEnemy
    INoiseListener <|.. AcidSpitterEnemy
    INoiseListener <|.. LurkerEnemy
    INoiseListener <|.. AmalgamEnemy
    INoiseListener <|.. SirenEnemy

    ILightSensitive <|.. AcidSpitterEnemy
    ILightSensitive <|.. LurkerEnemy
    ILightSensitive <|.. SirenEnemy
```

## 3. Принципы ООП и SOLID в коде

1. **Инкапсуляция**:
   - `Inventory`, `CampaignState`, `Player` и `BaseEnemy` скрывают внутренние словари/HP и меняют состояние только через валидирующие методы (`TakeDamage`, `TryCraft`, `MoveFromStashToLoadout`, `TryBarricade`).
2. **Наследование и Полиморфизм**:
   - `Entity` -> `Player`, `BaseEnemy`; 7 наследников `BaseEnemy` переопределяют `CreateInitialState()`, `CreateChaseOrCombatState()`, `ModifyIncomingDamage()` (броня и уязвимость спины у *Штабеля*, световая уязвимость у *Стража*) и `OnDeath()` (взрыв спор у *Споровика*).
   - Единый интерфейс `IDamageable` позволяет пулям и взрывам одинаково наносить урон и врагам, и игроку, и дверям/баррикадам.
3. **ISP (Принцип разделения интерфейсов) и LSP (Подстановка Лисков)**:
   - Вместо «толстого» `BaseEnemy` со светом и движением для всех, реакция на свет вынесена в `ILightSensitive` (реализуют только *Плевун*, *Теневой Ловец*, *Страж*), а реакция на звук — в `INoiseListener`. Слепой *Ветошник* и статичная *Споровик-Мина* не обязаны поддерживать ненужные контракты.
4. **DIP (Инверсия зависимостей)**:
   - Враги и состояния зависят от абстракции `IEnemyWorldContext`, а не от конкретного `GameWorld`.

## 4. Реализованные паттерны проектирования

| Паттерн | Где реализован | Зачем применён |
|---|---|---|
| **Strategy** | `src/Core/Items/WeaponTypes.cs` (`IWeapon`) | Сменяемое вооружение игрока (`PistolWeapon`, `ShotgunWeapon`, `RifleWeapon`) с разными баллистикой, разбросом и шумом без ветвлений в `GameWorld`. |
| **State (FSM)** | `src/Core/Patterns/StateMachine.cs`, `src/Core/Entities/EnemyStates.cs` | Разделение логики поведения 12 видов врагов (*Patrol, InvestigateSound, Chase, Stunned, FleeLight, RamCharge, HoundRush, SwarmFeed, CrateMimicry, OverlordSiege, SirenPsychic*) без гигантских `switch/if`. |
| **Observer** | `src/Core/Patterns/EventBus.cs` (`GameEventBus`) | Распространение звуковых импульсов с учётом затухания через стены, работа PDC-радара, HUD-сообщений и аудио-событий без жёстких ссылок между источником и получателем. |
| **Abstract Factory** | `src/Core/Entities/EnemyFactory.cs` (`IFloorEnemyFactory`) | `Floor1EnemyFactory`, `Floor2EnemyFactory`, `Floor3EnemyFactory` инкапсулируют правила спавна мобов под каждый этаж комплекса. |
| **Object Pool** | `src/Core/Patterns/ObjectPool.cs` | Переиспользование `Projectile`, `AcidPuddle`, `FlareEntity`, `GrenadeEntity`, `NoisePulse`, `ParticleEffect` без нагрузки на сборщик мусора (видно в реальном времени по `[F3]`). |
| **Live Inspector** | Встроен в `GameRenderer` по клавише `[F3]` | На защите можно вживую показать текущие состояния FSM над врагами, активные интерфейсы и счётчики всех `ObjectPool<T>`. |
