import { apiRequest } from './client'

/**
 * RPT-01 to RPT-07. The seven reads share a range; the cost is a decimal string because money is
 * `numeric(19,4)` and the converted ratios are plain numbers.
 */
export type ReportKey =
  | 'funnel'
  | 'time-to-fill'
  | 'cost-per-hire'
  | 'sources'
  | 'sla'
  | 'rejections'
  | 'terminations'

export interface ReportRange {
  from: string
  to: string
}

export interface FunnelRow {
  stageKey: string
  stageName: string
  position: number
  count: number
  conversion: number | null
}

export interface FunnelReport extends ReportRange {
  total: number
  stages: FunnelRow[]
}

export interface TimeToFillRow {
  vacancyId: string
  vacancyTitle: string
  hires: number
  averageBusinessDays: number
}

export interface TimeToFillReport extends ReportRange {
  hires: number
  averageBusinessDays: number
  vacancies: TimeToFillRow[]
}

export interface CostPerHireRow {
  vacancyId: string
  vacancyTitle: string
  hires: number
  cost: string
  costPerHire: string
}

export interface CostPerHireReport extends ReportRange {
  hires: number
  totalCost: string
  costPerHire: string
  vacancies: CostPerHireRow[]
}

export interface SourceRow {
  channelId: string
  channelName: string
  applications: number
  interviews: number
  hires: number
  hireRate: number
}

export interface SourceReport extends ReportRange {
  applications: number
  sources: SourceRow[]
}

export interface SlaRow {
  stageKey: string
  stageName: string
  targetDays: number
  applications: number
  medianActualDays: number
  withinTarget: number
  withinRate: number
  overdue: number
}

export interface SlaReport extends ReportRange {
  overdue: number
  stages: SlaRow[]
}

export interface RejectionRow {
  reasonCode: string
  reasonName: string
  stageKey: string
  stageName: string
  count: number
}

export interface RejectionReport extends ReportRange {
  total: number
  rejections: RejectionRow[]
}

export interface TerminationUnitRow {
  unitId: string
  unitName: string
  voluntary: number
  involuntary: number
  total: number
}

export interface TerminationMonthRow {
  month: string
  voluntary: number
  involuntary: number
  total: number
}

export interface TerminationReport extends ReportRange {
  voluntary: number
  involuntary: number
  total: number
  units: TerminationUnitRow[]
  months: TerminationMonthRow[]
}

function query(range: ReportRange): string {
  const params = new URLSearchParams({ from: range.from, to: range.to })
  return `?${params.toString()}`
}

export interface StageTimeRow {
  stageKey: string
  stageName: string
  count: number
  averageDays: number
  medianDays: number
  withinSla: number
  overdue: number
  slaDays: number
}

export interface RecruiterSlaRow {
  recruiterId: string
  recruiterName: string
  exits: number
  withinSla: number
  overdue: number
}

export interface TimeMetricsReport {
  from: string
  to: string
  response: { count: number; averageDays: number; medianDays: number }
  aging: StageTimeRow[]
  stages: StageTimeRow[]
  timeToFill: { hires: number; averageDays: number }
  recruiters: RecruiterSlaRow[]
}

export function timeMetrics(
  token: string,
  range: ReportRange,
  organizationId?: string,
  recruiterId?: string,
): Promise<TimeMetricsReport> {
  const params = new URLSearchParams({ from: range.from, to: range.to })

  if (organizationId) {
    params.set('organizationId', organizationId)
  }

  if (recruiterId) {
    params.set('recruiterId', recruiterId)
  }

  return apiRequest<TimeMetricsReport>(`/reports/time-metrics?${params.toString()}`, { token })
}

export function funnelReport(token: string, range: ReportRange): Promise<FunnelReport> {
  return apiRequest<FunnelReport>(`/reports/funnel${query(range)}`, { token })
}

export function timeToFillReport(token: string, range: ReportRange): Promise<TimeToFillReport> {
  return apiRequest<TimeToFillReport>(`/reports/time-to-fill${query(range)}`, { token })
}

export function costPerHireReport(token: string, range: ReportRange): Promise<CostPerHireReport> {
  return apiRequest<CostPerHireReport>(`/reports/cost-per-hire${query(range)}`, { token })
}

export function sourceReport(token: string, range: ReportRange): Promise<SourceReport> {
  return apiRequest<SourceReport>(`/reports/sources${query(range)}`, { token })
}

export function slaReport(token: string, range: ReportRange): Promise<SlaReport> {
  return apiRequest<SlaReport>(`/reports/sla${query(range)}`, { token })
}

export function rejectionReport(token: string, range: ReportRange): Promise<RejectionReport> {
  return apiRequest<RejectionReport>(`/reports/rejections${query(range)}`, { token })
}

export function terminationReport(token: string, range: ReportRange): Promise<TerminationReport> {
  return apiRequest<TerminationReport>(`/reports/terminations${query(range)}`, { token })
}
