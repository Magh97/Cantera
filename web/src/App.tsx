import { lazy, useEffect, useState } from 'react'
import { BrowserRouter, Route, Routes } from 'react-router'
import { resume, signOut, type Profile } from './api/session'
import { Login } from './screens/Login'
import { ChangePassword } from './screens/ChangePassword'
import { AreaPending } from './screens/AreaPending'
import { AppShell } from './shell/AppShell'
import { t } from './i18n/language'

// One chunk per screen: the sign-in sheet and the shell are the only eager code.
const TemplateList = lazy(() => import('./screens/templates/TemplateList').then((m) => ({ default: m.TemplateList })))
const TemplateEditor = lazy(() => import('./screens/templates/TemplateEditor').then((m) => ({ default: m.TemplateEditor })))
const ChannelsScreen = lazy(() => import('./screens/catalogs/ChannelsScreen').then((m) => ({ default: m.ChannelsScreen })))
const PublicationTemplatesScreen = lazy(() => import('./screens/catalogs/PublicationTemplatesScreen').then((m) => ({ default: m.PublicationTemplatesScreen })))
const DocumentTypesScreen = lazy(() => import('./screens/catalogs/DocumentTypesScreen').then((m) => ({ default: m.DocumentTypesScreen })))
const ContractTemplatesScreen = lazy(() => import('./screens/catalogs/ContractTemplatesScreen').then((m) => ({ default: m.ContractTemplatesScreen })))
const NotificationCenterScreen = lazy(() => import('./screens/notifications/NotificationCenterScreen').then((m) => ({ default: m.NotificationCenterScreen })))
const TimeDashboardScreen = lazy(() => import('./screens/reports/TimeDashboardScreen').then((m) => ({ default: m.TimeDashboardScreen })))
const ClientInboxScreen = lazy(() => import('./screens/clients/ClientInboxScreen').then((m) => ({ default: m.ClientInboxScreen })))
const PlacementScreen = lazy(() => import('./screens/clients/PlacementScreen').then((m) => ({ default: m.PlacementScreen })))
const QuestionnaireList = lazy(() => import('./screens/questionnaires/QuestionnaireList').then((m) => ({ default: m.QuestionnaireList })))
const QuestionnaireEditor = lazy(() => import('./screens/questionnaires/QuestionnaireEditor').then((m) => ({ default: m.QuestionnaireEditor })))
const StaffList = lazy(() => import('./screens/staff/StaffList').then((m) => ({ default: m.StaffList })))
const EmployeeDetail = lazy(() => import('./screens/staff/EmployeeDetail').then((m) => ({ default: m.EmployeeDetail })))
const RosterImport = lazy(() => import('./screens/staff/RosterImport').then((m) => ({ default: m.RosterImport })))
const OrgScreen = lazy(() => import('./screens/org/OrgScreen').then((m) => ({ default: m.OrgScreen })))
const ChartScreen = lazy(() => import('./screens/org/ChartScreen').then((m) => ({ default: m.ChartScreen })))
const RequestWizard = lazy(() => import('./screens/requests/RequestWizard').then((m) => ({ default: m.RequestWizard })))
const RequestInbox = lazy(() => import('./screens/requests/RequestInbox').then((m) => ({ default: m.RequestInbox })))
const RequestDetailScreen = lazy(() => import('./screens/requests/RequestDetailScreen').then((m) => ({ default: m.RequestDetailScreen })))
const AssignmentScreen = lazy(() => import('./screens/assignments/AssignmentScreen').then((m) => ({ default: m.AssignmentScreen })))
const VacancyList = lazy(() => import('./screens/vacancies/VacancyList').then((m) => ({ default: m.VacancyList })))
const VacancyDetailScreen = lazy(() => import('./screens/vacancies/VacancyDetailScreen').then((m) => ({ default: m.VacancyDetailScreen })))
const VacancyPipelineScreen = lazy(() => import('./screens/vacancies/VacancyPipelineScreen').then((m) => ({ default: m.VacancyPipelineScreen })))
const VacancyQuestionnaireScreen = lazy(() => import('./screens/vacancies/VacancyQuestionnaireScreen').then((m) => ({ default: m.VacancyQuestionnaireScreen })))
const InterviewAgenda = lazy(() => import('./screens/interviews/InterviewAgenda').then((m) => ({ default: m.InterviewAgenda })))
const FinalistComparisonScreen = lazy(() => import('./screens/vacancies/FinalistComparisonScreen').then((m) => ({ default: m.FinalistComparisonScreen })))
const OfferScreen = lazy(() => import('./screens/vacancies/OfferScreen').then((m) => ({ default: m.OfferScreen })))
const ContractScreen = lazy(() => import('./screens/vacancies/ContractScreen').then((m) => ({ default: m.ContractScreen })))
const ReportScreen = lazy(() => import('./screens/reports/ReportScreen').then((m) => ({ default: m.ReportScreen })))
const SettingsScreen = lazy(() => import('./screens/settings/SettingsScreen').then((m) => ({ default: m.SettingsScreen })))
const AdminApprovalsScreen = lazy(() => import('./screens/settings/AdminApprovalsScreen').then((m) => ({ default: m.AdminApprovalsScreen })))
const AuditScreen = lazy(() => import('./screens/audit/AuditScreen').then((m) => ({ default: m.AuditScreen })))
const AuditDetailScreen = lazy(() => import('./screens/audit/AuditDetailScreen').then((m) => ({ default: m.AuditDetailScreen })))
const LicenseScreen = lazy(() => import('./screens/license/LicenseScreen').then((m) => ({ default: m.LicenseScreen })))
const SecurityScreen = lazy(() => import('./screens/security/SecurityScreen').then((m) => ({ default: m.SecurityScreen })))
const IntakeQueue = lazy(() => import('./screens/candidates/IntakeQueue').then((m) => ({ default: m.IntakeQueue })))
const CandidateSearch = lazy(() => import('./screens/candidates/CandidateSearch').then((m) => ({ default: m.CandidateSearch })))
const CandidateDetailScreen = lazy(() => import('./screens/candidates/CandidateDetailScreen').then((m) => ({ default: m.CandidateDetailScreen })))
const HealthQuestionnaireScreen = lazy(() => import('./screens/health/HealthQuestionnaireScreen').then((m) => ({ default: m.HealthQuestionnaireScreen })))
const HealthDashboardScreen = lazy(() => import('./screens/health/HealthDashboardScreen').then((m) => ({ default: m.HealthDashboardScreen })))
const RequestApproverScreen = lazy(() => import('./screens/requests/RequestApproverScreen').then((m) => ({ default: m.RequestApproverScreen })))

/**
 * Three states: resuming a stored session, anonymous, signed in. The resuming state is a
 * skeleton shaped like the sign-in sheet, never a blank page and never a spinner.
 */
export default function App() {
  const [profile, setProfile] = useState<Profile | null>(null)
  const [resuming, setResuming] = useState(true)

  useEffect(() => {
    let alive = true
    resume().then((restored) => {
      if (!alive) {
        return
      }
      setProfile(restored)
      setResuming(false)
    })
    return () => {
      alive = false
    }
  }, [])

  if (resuming) {
    return (
      <main className="login" aria-busy="true">
        <section className="login__sheet" aria-hidden="true">
          <span className="skeleton skeleton--label" />
          <span className="skeleton skeleton--title" />
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--button" />
        </section>
      </main>
    )
  }

  if (!profile) {
    return <Login onSignedIn={setProfile} />
  }

  async function handleSignOut() {
    await signOut()
    setProfile(null)
  }

  // S-08. A temporary password only opens the password-change sheet; the API refuses the
  // business routes with PASSWORD_CHANGE_REQUIRED until it is replaced.
  if (profile.mustChangePassword) {
    return (
      <ChangePassword
        profile={profile}
        onChanged={setProfile}
        onSignedOut={() => setProfile(null)}
      />
    )
  }

  return (
    <BrowserRouter>
      <Routes>
        <Route element={<AppShell profile={profile} onSignedOut={handleSignOut} />}>
          <Route
            index
            element={
              <AreaPending title={t('Inicio', 'Home')} release="0.1.1">
                {t(
                  'El panel reúne las solicitudes que esperan tu decisión, las postulaciones atrasadas y las vacantes abiertas sin candidatos. Se construye cuando existan solicitudes que contar.',
                  'The dashboard gathers the requests awaiting your decision, the overdue applications and the open vacancies without candidates. It is built once there are requests to count.',
                )}
              </AreaPending>
            }
          />
          <Route path="solicitudes" element={<RequestInbox />} />
          <Route path="solicitudes/nueva" element={<RequestWizard />} />
          <Route path="solicitudes/:id" element={<RequestDetailScreen />} />
          <Route path="asignacion" element={<AssignmentScreen />} />
          <Route path="vacantes" element={<VacancyList />} />
          <Route path="vacantes/:id" element={<VacancyDetailScreen />} />
          <Route path="vacantes/:id/embudo" element={<VacancyPipelineScreen />} />
          <Route path="vacantes/:id/cuestionario" element={<VacancyQuestionnaireScreen />} />
          <Route path="vacantes/:id/finalistas" element={<FinalistComparisonScreen />} />
          <Route path="vacantes/:id/postulaciones/:applicationId/oferta" element={<OfferScreen />} />
          <Route path="vacantes/:id/postulaciones/:applicationId/contrato" element={<ContractScreen />} />
          <Route path="candidatos" element={<IntakeQueue />} />
          <Route path="candidatos/buscar" element={<CandidateSearch />} />
          <Route path="candidatos/:id" element={<CandidateDetailScreen />} />
          <Route path="entrevistas" element={<InterviewAgenda />} />
          <Route path="notificaciones" element={<NotificationCenterScreen />} />
          <Route path="tiempos" element={<TimeDashboardScreen />} />
          <Route path="clientes" element={<ClientInboxScreen />} />
          <Route path="colocaciones" element={<PlacementScreen />} />
          <Route path="seguridad" element={<SecurityScreen />} />
          <Route path="reportes" element={<ReportScreen />} />
          <Route path="salud" element={<HealthQuestionnaireScreen />} />
          <Route path="salud/tablero" element={<HealthDashboardScreen />} />
          <Route path="catalogos" element={<TemplateList />} />
          <Route path="catalogos/plantillas/nueva" element={<TemplateEditor />} />
          <Route path="catalogos/plantillas/:id" element={<TemplateEditor />} />
          <Route path="catalogos/canales" element={<ChannelsScreen />} />
          <Route path="catalogos/publicacion" element={<PublicationTemplatesScreen />} />
          <Route path="catalogos/documentos" element={<DocumentTypesScreen />} />
          <Route path="catalogos/contratos" element={<ContractTemplatesScreen />} />
          <Route path="catalogos/cuestionarios" element={<QuestionnaireList />} />
          <Route path="catalogos/cuestionarios/nuevo" element={<QuestionnaireEditor />} />
          <Route path="catalogos/cuestionarios/:id" element={<QuestionnaireEditor />} />
          <Route path="catalogos/personal" element={<StaffList />} />
          <Route path="catalogos/personal/importar" element={<RosterImport />} />
          <Route path="catalogos/personal/:id" element={<EmployeeDetail />} />
          <Route path="catalogos/organizacion" element={<OrgScreen />} />
          <Route path="catalogos/organigrama" element={<ChartScreen />} />
          <Route path="catalogos/aprobadores" element={<RequestApproverScreen />} />
          {profile.roles.includes('administrator') ? (
            <>
              <Route path="administracion" element={<SettingsScreen />} />
              <Route path="administracion/aprobaciones" element={<AdminApprovalsScreen />} />
              <Route path="administracion/licencia" element={<LicenseScreen />} />
              <Route path="administracion/auditoria" element={<AuditScreen />} />
              <Route path="administracion/auditoria/:id" element={<AuditDetailScreen />} />
            </>
          ) : null}
          <Route
            path="*"
            element={
              <AreaPending title={t('Esta ruta no existe', 'This route does not exist')} release="0.1.1">
                {t(
                  'La dirección que abriste no corresponde a ninguna área del sistema.',
                  'The address you opened does not match any area of the system.',
                )}
              </AreaPending>
            }
          />
        </Route>
      </Routes>
    </BrowserRouter>
  )
}





