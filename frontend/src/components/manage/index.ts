// DESIGN-D6-20261206: management and tablet patterns (Ayarlar, Parametreler, Kullanicilar, IceAktarma, TabletGaz, TabletRamak, Asistan, IsAkisi).
export { DetailDrawer, DrawerLayout } from './drawer'
export { PublishFlow, publishSteps, type PublishStage } from './publish-flow'
export { ChoiceTiles, QuickProgress, RangeMeter, ReadingState, TabletSwitch, readingState, type ChoiceOption, type ReadingStateKind } from './tablet'
export { AssistantDecisionNote, AssistantPanel, SuggestionCard, type SuggestionSource } from './assistant-panel'
export { FlowDiagram, type FlowEdge, type FlowNode } from './flow-diagram'
export { fillText, manageCopy, useManageCopy, type ManageCopy } from './manage-copy'
