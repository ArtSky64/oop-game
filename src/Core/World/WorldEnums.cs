namespace SubZeroProtocol.Core.World
{
    public enum TileType
    {
        Void = 0,
        Floor = 1,
        Wall = 2,
        Pillar = 3,
        Furniture = 4,
        Water = 5,
        BiolumFloor = 6,
        ElevatorPad = 7,
        CorridorFloor = 8,
        CarpetFloor = 9,
        SteelGrate = 10,
        OvergrownFloor = 11
    }

    public enum RoomTheme
    {
        SurfaceHub,
        ElevatorShaft,
        AdminOffice,
        Archive,
        Cafeteria,
        MaintenanceTunnel,
        SecurityVault,
        GeneratorRoom,
        VivariumLab,
        ContainmentBox,
        ReactorHall,
        MyceliumCore,
        OvergrownTech
    }

    public enum HazardType
    {
        None,
        GasLeak,
        Flooded,
        Strobe
    }

    public enum PropKind
    {
        OfficeDesk,
        FilingCabinet,
        DiningTable,
        KitchenFridge,
        ArchiveRack,
        BioPod,
        OperatingTable,
        GeneratorUnit,
        PipeCluster,
        FungalTendril
    }
}
