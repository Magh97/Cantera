import { useEffect, useState } from 'react'
import { BrowserRouter, Route, Routes } from 'react-router'
import { resume, signOut, type Profile } from './api/session'
import { Login } from './screens/Login'
import { AreaPending } from './screens/AreaPending'
import { TemplateList } from './screens/templates/TemplateList'
import { TemplateEditor } from './screens/templates/TemplateEditor'
import { ChannelsScreen } from './screens/catalogs/ChannelsScreen'
import { PublicationTemplatesScreen } from './screens/catalogs/PublicationTemplatesScreen'
import { DocumentTypesScreen } from './screens/catalogs/DocumentTypesScreen'
import { ContractTemplatesScreen } from './screens/catalogs/ContractTemplatesScreen'
import { NotificationCenterScreen } from './screens/notifications/NotificationCenterScreen'
import { TimeDashboardScreen } from './screens/reports/TimeDashboardScreen'
import { ClientInboxScreen } from './screens/clients/ClientInboxScreen'
import { PlacementScreen } from './screens/clients/PlacementScreen'
import { QuestionnaireList } from './screens/questionnaires/QuestionnaireList'
import { QuestionnaireEditor } from './screens/questionnaires/QuestionnaireEditor'
import { StaffList } from './screens/staff/StaffList'
import { EmployeeDetail } from './screens/staff/EmployeeDetail'
import { RosterImport } from './screens/staff/RosterImport'
import { OrgScreen } from './screens/org/OrgScreen'
import { ChartScreen } from './screens/org/ChartScreen'
import { RequestWizard } from './screens/requests/RequestWizard'
import { RequestInbox } from './screens/requests/RequestInbox'
import { RequestDetailScreen } from './screens/requests/RequestDetailScreen'
import { AssignmentScreen } from './screens/assignments/AssignmentScreen'
import { VacancyList } from './screens/vacancies/VacancyList'
import { VacancyDetailScreen } from './screens/vacancies/VacancyDetailScreen'
import { VacancyPipelineScreen } from './screens/vacancies/VacancyPipelineScreen'
import { VacancyQuestionnaireScreen } from './screens/vacancies/VacancyQuestionnaireScreen'
import { InterviewAgenda } from './screens/interviews/InterviewAgenda'
import { FinalistComparisonScreen } from './screens/vacancies/FinalistComparisonScreen'
import { OfferScreen } from './screens/vacancies/OfferScreen'
import { ContractScreen } from './screens/vacancies/ContractScreen'
import { ReportScreen } from './screens/reports/ReportScreen'
import { SettingsScreen } from './screens/settings/SettingsScreen'
import { AuditScreen } from './screens/audit/AuditScreen'
import { AuditDetailScreen } from './screens/audit/AuditDetailScreen'
import { LicenseScreen } from './screens/license/LicenseScreen'
import { SecurityScreen } from './screens/security/SecurityScreen'
import { IntakeQueue } from './screens/candidates/IntakeQueue'
import { CandidateSearch } from './screens/candidates/CandidateSearch'
import { CandidateDetailScreen } from './screens/candidates/CandidateDetailScreen'
import { AppShell } from './shell/AppShell'
import { HealthQuestionnaireScreen } from './screens/health/HealthQuestionnaireScreen'
import { HealthDashboardScreen } from './screens/health/HealthDashboardScreen'
import { RequestApproverScreen } from './screens/requests/RequestApproverScreen'
import { t } from './i18n/language'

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





