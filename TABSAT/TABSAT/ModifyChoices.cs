
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TABSAT
{
    internal class ModifyChoices
    {
        public enum AreaChoices : byte
        {
            None,
            Everywhere,
            Sections,
            WithinRadius,
            BeyondRadius
        }

        public enum MutantChoices : byte
        {
            ReplaceWithGiants,
            ReplaceWithMutants,
            MoveToGiants,
            MoveToMutants,
            MoveToGiantsPerQuadrant,
            MoveToMutantsPerQuadrant
        }

        internal readonly AreaChoices PopulationArea;
        internal readonly byte PopulationSections;
        internal readonly byte PopulationRadius;
        internal readonly bool ScaleIdle;
        internal readonly bool ScaleActive;
        internal readonly byte PopulationScale;
        internal readonly SortedDictionary<LevelEntities.ScalableZombieGroups, byte> ScalableZombieGroupFactors;
        internal readonly byte GiantScale;
        internal readonly byte MutantScale;
        internal readonly AreaChoices VODArea;
        internal readonly byte VODSections;
        internal readonly byte VODRadius;
        internal readonly byte VODSmallScale;
        internal readonly byte VODMediumScale;
        internal readonly byte VODLargeScale;
        internal readonly ushort GiftFood;
        internal readonly ushort GiftEnergy;
        internal readonly ushort GiftWorkers;
        internal readonly byte GiftCount;
        internal readonly LevelEntities.GiftableTypes Gift;
        internal readonly AreaChoices MutantsArea;
        internal readonly byte MutantsSections;
        internal readonly byte MutantsRadius;
        internal readonly MutantChoices Mutants;
        internal readonly AreaChoices FogArea;
        internal readonly byte FogSections;
        internal readonly byte FogRadius;
        internal readonly bool FogShowFullVision;
        internal readonly bool FillGold;
        internal readonly bool FillWood;
        internal readonly bool FillStone;
        internal readonly bool FillIron;
        internal readonly bool FillOil;
        internal readonly bool FasterSwarms;
        internal readonly bool ChangeEasy;
        internal readonly SaveReader.SwarmDirections EasySwarms;
        internal readonly bool ChangeHard;
        internal readonly SaveReader.SwarmDirections HardSwarms;
        internal readonly bool ChangeTheme;
        internal readonly SaveReader.ThemeType Theme;
        internal readonly bool DisableMayors;
        internal readonly bool RemoveReclaimables;

        internal ModifyChoices(
            in AreaChoices PopulationArea,
            in byte PopulationSections,
            in byte PopulationRadius,
            in bool ScaleIdle,
            in bool ScaleActive,
            byte PopulationScale,
            in SortedDictionary<LevelEntities.ScalableZombieGroups, byte> ScalableZombieGroupFactors,
            in byte GiantScale,
            in byte MutantScale,
            in AreaChoices VODArea,
            in byte VODSections,
            in byte VODRadius,
            byte VODSmallScale,
            byte VODMediumScale,
            byte VODLargeScale,
            in ushort GiftFood,
            in ushort GiftEnergy,
            in ushort GiftWorkers,
            in byte GiftCount,
            in LevelEntities.GiftableTypes Gift,
            in AreaChoices MutantsArea,
            in byte MutantsSections,
            in byte MutantsRadius,
            in MutantChoices Mutants,
            in AreaChoices FogArea,
            in byte FogSections,
            in byte FogRadius,
            in bool FogShowFullVision,
            in bool FillGold,
            in bool FillWood,
            in bool FillStone,
            in bool FillIron,
            in bool FillOil,
            in bool FasterSwarms,
            in bool ChangeEasy,
            in SaveReader.SwarmDirections EasySwarms,
            in bool ChangeHard,
            in SaveReader.SwarmDirections HardSwarms,
            in bool ChangeTheme,
            in SaveReader.ThemeType Theme,
            in bool DisableMayors,
            in bool RemoveReclaimables
            )
        {
            this.PopulationArea = PopulationArea;
            this.PopulationSections = PopulationSections;
            this.PopulationRadius = PopulationRadius;
            this.ScaleIdle = ScaleIdle;
            this.ScaleActive = ScaleActive;
            this.PopulationScale = PopulationScale;
            this.ScalableZombieGroupFactors = ScalableZombieGroupFactors;
            this.GiantScale = GiantScale;
            this.MutantScale = MutantScale;
            this.VODArea = VODArea;
            this.VODSections = VODSections;
            this.VODRadius = VODRadius;
            this.VODSmallScale = VODSmallScale;
            this.VODMediumScale = VODMediumScale;
            this.VODLargeScale = VODLargeScale;
            this.GiftFood = GiftFood;
            this.GiftEnergy = GiftEnergy;
            this.GiftWorkers = GiftWorkers;
            this.GiftCount = GiftCount;
            this.Gift = Gift;
            this.MutantsArea = MutantsArea;
            this.MutantsSections = MutantsSections;
            this.MutantsRadius = MutantsRadius;
            this.Mutants = Mutants;
            this.FogArea = FogArea;
            this.FogSections = FogSections;
            this.FogRadius = FogRadius;
            this.FogShowFullVision = FogShowFullVision;
            this.FillGold = FillGold;
            this.FillWood = FillWood;
            this.FillStone = FillStone;
            this.FillIron = FillIron;
            this.FillOil = FillOil;
            this.FasterSwarms = FasterSwarms;
            this.ChangeEasy = ChangeEasy;
            this.EasySwarms = EasySwarms;
            this.ChangeHard = ChangeHard;
            this.HardSwarms = HardSwarms;
            this.ChangeTheme = ChangeTheme;
            this.Theme = Theme;
            this.DisableMayors = DisableMayors;
            this.RemoveReclaimables = RemoveReclaimables;
        }

        internal static bool modifySave( ModifyChoices choices, SaveEditor dataEditor, MainWindow.StatusWriterDelegate statusWriter )
        {
            void log( string text, AreaChoices area, Byte sections, Byte radius )
            {
                String areaText;
                switch( area )
                {
                    case AreaChoices.Everywhere:
                        areaText = "";
                        break;
                    case AreaChoices.Sections:
                        areaText = "（范围：分区" + formatSections( sections ) + "）";
                        break;
                    case AreaChoices.WithinRadius:
                        areaText = "（范围：半径 " + radius + " 格内）";
                        break;
                    case AreaChoices.BeyondRadius:
                        areaText = "（范围：半径 " + radius + " 格外）";
                        break;
                    default:
                        throw new NotImplementedException( "Unimplemented choice: " + area );
                }
                statusWriter( String.Format( text, areaText ) );
            }

            void logScale( String name, AreaChoices area, Byte sections, Byte radius, Byte scale, bool scaleOverride = false )
            {
                if( scale != 100U || scaleOverride )
                {
                    log( "缩放 " + name + ( scale == 100 ? "（按类型）{0}" : " " + scale + "%{0}。" ), area, sections, radius );
                }
            }

            try
            {
                // Zombie Population Scaling
                SaveReader.ItemInArea popArea = dataEditor.getItemInArea( choices.PopulationArea, choices.PopulationSections, choices.PopulationRadius );
                if( popArea != null )
                {
                    byte popScale = choices.PopulationScale;
                    // Log Idle/Active/Both using choices.ScaleIdle, choices.ScaleActive..?
                    if( popScale != 100U )
                    {
                        logScale( "僵尸数量", choices.PopulationArea, choices.PopulationSections, choices.PopulationRadius, popScale );
                        dataEditor.scalePopulation( popScale, choices.ScaleIdle, choices.ScaleActive, popArea );
                    }
                    else if( choices.ScalableZombieGroupFactors.Any() )
                    {
                        logScale( "僵尸数量", choices.PopulationArea, choices.PopulationSections, choices.PopulationRadius, popScale, true );
                        dataEditor.scalePopulation( choices.ScalableZombieGroupFactors, choices.ScaleIdle, choices.ScaleActive, popArea );
                    }
                    logScale( "巨人数量", choices.PopulationArea, choices.PopulationSections, choices.PopulationRadius, choices.GiantScale );
                    dataEditor.scaleEntities( (UInt64) LevelEntities.HugeTypes.Giant, choices.GiantScale, popArea, true );
                    logScale( "变异者数量", choices.PopulationArea, choices.PopulationSections, choices.PopulationRadius, choices.MutantScale );
                    dataEditor.scaleEntities( (UInt64) LevelEntities.HugeTypes.Mutant, choices.MutantScale, popArea, true );
                }

                // VODs
                /*if( choices.ResizeVODs )
                {
                    statusWriter( "Replacing all VOD buildings with " + LevelEntities.vodSizesNames[choices.VodSize] + '.' );
                    dataEditor.resizeVODs( choices.VodSize );
                }
                else*/
                SaveReader.ItemInArea vodArea = dataEditor.getItemInArea( choices.VODArea, choices.VODSections, choices.VODRadius );
                if( vodArea != null )
                {
                    logScale( "住宅数量", choices.VODArea, choices.VODSections, choices.VODRadius, choices.VODSmallScale );
                    dataEditor.scaleEntities( (UInt64) LevelEntities.VODTypes.DoomBuildingSmall, choices.VODSmallScale, vodArea );
                    logScale( "酒馆数量", choices.VODArea, choices.VODSections, choices.VODRadius, choices.VODMediumScale );
                    dataEditor.scaleEntities( (UInt64) LevelEntities.VODTypes.DoomBuildingMedium, choices.VODMediumScale, vodArea );
                    logScale( "市政厅数量", choices.VODArea, choices.VODSections, choices.VODRadius, choices.VODLargeScale );
                    dataEditor.scaleEntities( (UInt64) LevelEntities.VODTypes.DoomBuildingLarge, choices.VODLargeScale, vodArea );
                }

                // Command Center Extras
                if( choices.GiftFood != 0 || choices.GiftEnergy != 0 || choices.GiftWorkers != 0 )
                {
                    statusWriter( "Adding Command Center extra supplies,"
                        + ( choices.GiftFood > 0 ? " Food: +" + choices.GiftFood : "" )
                        + ( choices.GiftEnergy > 0 ? " Energy: +" + choices.GiftEnergy : "" )
                        + ( choices.GiftWorkers > 0 ? " Workers: +" + choices.GiftWorkers : "" )
                        + '.' );
                    dataEditor.addExtraSupplies( choices.GiftFood, choices.GiftEnergy, choices.GiftWorkers );
                }

                if( choices.GiftCount != 0 )
                {
                    statusWriter( "赠送 " + choices.GiftCount + " 个" + LevelEntities.giftableTypeNames[choices.Gift] + "。" );
                    dataEditor.giftEntities( choices.Gift, choices.GiftCount );
                }

                // Mutants
                SaveReader.InArea mutantsInArea = dataEditor.getInArea( choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                if( mutantsInArea != null )
                {
                    switch( choices.Mutants )
                    {
                        case MutantChoices.ReplaceWithGiants:
                            log( "将全部变异者替换为巨人{0}。", choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                            dataEditor.replaceHugeZombies( true, mutantsInArea );
                            break;
                        case MutantChoices.ReplaceWithMutants:
                            log( "将全部巨人替换为变异者{0}。", choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                            dataEditor.replaceHugeZombies( false, mutantsInArea );
                            break;
                        case MutantChoices.MoveToGiants:
                            log( "将变异者移至全图最远的巨人处{0}。", choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                            dataEditor.relocateMutants( true, false, mutantsInArea );
                            break;
                        case MutantChoices.MoveToMutants:
                            log( "将变异者移至全图最远的变异者处{0}。", choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                            dataEditor.relocateMutants( false, false, mutantsInArea );
                            break;
                        case MutantChoices.MoveToGiantsPerQuadrant:
                            log( "尽可能按方位象限将变异者移至最远的巨人处{0}。", choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                            dataEditor.relocateMutants( true, true, mutantsInArea );
                            break;
                        case MutantChoices.MoveToMutantsPerQuadrant:
                            log( "按方位象限将变异者移至最远的变异者处{0}。", choices.MutantsArea, choices.MutantsSections, choices.MutantsRadius );
                            dataEditor.relocateMutants( false, true, mutantsInArea );
                            break;
                        default:
                            throw new NotImplementedException( "Unimplemented choice: " + choices.Mutants );
                    }
                }

                // Fill Resource Storage
                if( choices.FillGold || choices.FillWood || choices.FillStone || choices.FillIron || choices.FillOil )
                {
                    statusWriter( "填充指定资源的仓库："
                        + ( choices.FillGold ? " 金币；" : "" )
                        + ( choices.FillWood ? " 木材；" : "" )
                        + ( choices.FillStone ? " 石料；" : "" )
                        + ( choices.FillIron ? " 铁；" : "" )
                        + ( choices.FillOil ? " 石油；" : "" ) );
                    dataEditor.fillStorage( choices.FillGold, choices.FillWood, choices.FillStone, choices.FillIron, choices.FillOil );
                }

                // Fog of War
                switch( choices.FogArea )
                {
                    case AreaChoices.None:
                        break;
                    case AreaChoices.Everywhere:
                        if( choices.FogShowFullVision )
                        {
                            statusWriter( "揭示全图。" );
                            dataEditor.showFullMap();
                        }
                        else
                        {
                            statusWriter( "移除全部迷雾。" );
                            dataEditor.removeFogSections( MapNavigation.ALL_DIRECTIONS );
                        }
                        break;
                    case AreaChoices.Sections:
                        statusWriter( "移除迷雾（范围：分区" + formatSections( choices.FogSections ) + "）。" );
                        dataEditor.removeFogSections( choices.FogSections );
                        break;
                    case AreaChoices.WithinRadius:
                        statusWriter( "移除迷雾（范围：半径 " + choices.FogRadius + " 格内）。" );
                        dataEditor.removeFog( choices.FogRadius, true );
                        break;
                    case AreaChoices.BeyondRadius:
                        statusWriter( "移除迷雾（范围：半径 " + choices.FogRadius + " 格外）。" );
                        dataEditor.removeFog( choices.FogRadius );
                        break;
                    default:
                        throw new NotImplementedException( "Unimplemented choice: " + choices.FogArea );
                }

                // Swarms
                if( choices.FasterSwarms )
                {
                    statusWriter( "将僵尸潮设置为 50 天挑战的时间表。" );
                    dataEditor.fasterSwarms();
                }
                if( choices.ChangeEasy )
                {
                    statusWriter( "前期僵尸潮来向数量：" + SaveReader.SwarmDirectionsNames[choices.EasySwarms] + "。" );
                    dataEditor.setSwarms( true, choices.EasySwarms );
                }
                if( choices.ChangeHard )
                {
                    statusWriter( "后期僵尸潮来向数量：" + SaveReader.SwarmDirectionsNames[choices.HardSwarms] + "。" );
                    dataEditor.setSwarms( false, choices.HardSwarms );
                }

                // General Rules
                if( choices.ChangeTheme )
                {
                    statusWriter( "更改地图主题为：" + SaveReader.themeTypeNames[choices.Theme] + "。" );
                    dataEditor.changeTheme( choices.Theme );
                }
                if( choices.DisableMayors )
                {
                    statusWriter( "禁用市长。" );
                    dataEditor.disableMayors();
                }
                if( choices.RemoveReclaimables )
                {
                    statusWriter( "移除中立建筑与可拾取物。" );
                    dataEditor.removeReclaimables();
                }

                dataEditor.save();
            }
            catch( Exception e )
            {
                Console.Error.WriteLine( "修改存档时出现问题：" + e.Message + Environment.NewLine + e.StackTrace );
                statusWriter( "修改存档时出现问题：" + e.Message );
                return false;
            }
            return true;
        }

        private static String formatSections( byte sections )
        {
            StringBuilder sb = new StringBuilder();

            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.NORTHWEST ) )
            {
                sb.Append( " NW" );
            }
            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.NORTH ) )
            {
                sb.Append( " N" );
            }
            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.NORTHEAST ) )
            {
                sb.Append( " NE" );
            }

            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.WEST ) )
            {
                sb.Append( " W" );
            }

            sb.Append( " C" );

            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.EAST ) )
            {
                sb.Append( " E" );
            }

            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.SOUTHWEST ) )
            {
                sb.Append( " SW" );
            }
            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.SOUTH ) )
            {
                sb.Append( " S" );
            }
            if( MapNavigation.containsDirection( sections, MapNavigation.Direction.SOUTHEAST ) )
            {
                sb.Append( " SE" );
            }

            return sb.ToString();
        }
    }
}
