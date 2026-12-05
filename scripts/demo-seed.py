"""Loads the demo data the container is evaluated with.

Talks to a running installation over HTTPS, exactly as the screens do, so every row is created by
the same routes and the same rules a person would exercise. It is idempotent about the accounts it
signs in with — an existing one gets its roles replaced — and it expects the structure to be absent,
which is what `scripts/reset-dev-data.sql` leaves behind.

When the administrator has a second factor, export CANTERA_MFA_SECRET with the TOTP secret before
running it; the login includes the current code.

    python scripts/demo-seed.py                        # https://localhost
    CANTERA_BASE=https://cantera.local python scripts/demo-seed.py
"""

import base64
import hashlib
import hmac
import json
import os
import ssl
import struct
import sys
import time
import urllib.error
import urllib.request
import uuid

BASE = os.environ.get("CANTERA_BASE", "https://localhost") + "/api/v1"
PASSWORD = "Cantera.2026!"
CONTEXT = ssl.create_default_context()
CONTEXT.check_hostname = False
CONTEXT.verify_mode = ssl.CERT_NONE


def call(method, path, payload=None, token=None):
    body = None if payload is None else json.dumps(payload, ensure_ascii=False).encode("utf-8")
    request = urllib.request.Request(f"{BASE}{path}", data=body, method=method)
    request.add_header("Content-Type", "application/json")
    if token:
        request.add_header("Authorization", f"Bearer {token}")

    try:
        with urllib.request.urlopen(request, context=CONTEXT) as response:
            text = response.read().decode("utf-8")
            return json.loads(text) if text else None
    except urllib.error.HTTPError as failure:
        detail = failure.read().decode("utf-8")
        raise SystemExit(f"{method} {path} -> {failure.code} {detail}") from failure


def post(path, payload=None, token=None):
    return call("POST", path, payload if payload is not None else {}, token)


def upload(path, filename, content, token):
    """One multipart upload, because a CV is a file and the endpoint expects a file."""
    boundary = f"----cantera{uuid.uuid4().hex}"
    head = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'
        "Content-Type: application/pdf\r\n\r\n"
    ).encode("utf-8")
    tail = f"\r\n--{boundary}--\r\n".encode("utf-8")

    request = urllib.request.Request(f"{BASE}{path}", data=head + content + tail, method="POST")
    request.add_header("Content-Type", f"multipart/form-data; boundary={boundary}")
    request.add_header("Authorization", f"Bearer {token}")

    try:
        with urllib.request.urlopen(request, context=CONTEXT) as response:
            return json.loads(response.read().decode("utf-8"))
    except urllib.error.HTTPError as failure:
        detail = failure.read().decode("utf-8")
        raise SystemExit(f"POST {path} -> {failure.code} {detail}") from failure


def totp(secret):
    """The code an authenticator app would show; only needed when the admin has a factor."""
    key = base64.b32decode(secret)
    step = int(time.time()) // 30
    digest = hmac.new(key, struct.pack(">Q", step), hashlib.sha1).digest()
    offset = digest[-1] & 0x0F
    value = (struct.unpack(">I", digest[offset:offset + 4])[0] & 0x7FFFFFFF) % 1_000_000
    return str(value).zfill(6)


def token(email):
    payload = {"email": email, "password": PASSWORD}
    secret = os.environ.get("CANTERA_MFA_SECRET")

    if secret:
        payload["code"] = totp(secret)

    body = call("POST", "/auth/login", payload)

    if "accessToken" not in body:
        raise SystemExit(
            f"{email} answered a second-factor challenge. Export CANTERA_MFA_SECRET with the "
            "administrator's TOTP secret (and enroll it once through the login screen)."
        )

    return body["accessToken"]


def main():
    admin = token("admin@acme.test")

    people = [
        {"email": "jefe@acme.test", "fullName": "Ana Ruvalcaba", "roles": ["requester", "approver"]},
        {"email": "direccion@acme.test", "fullName": "Marta Cepeda", "roles": ["direction"]},
        {"email": "reclutador@acme.test", "fullName": "Iván Pardo", "roles": ["recruiter"]},
        # The override path belongs to an approver who can also work the offer screen.
        {"email": "aprobador@acme.test", "fullName": "Sofía Delgado", "roles": ["recruiter", "approver"]},
    ]

    for person in people:
        try:
            post("/users", {**person, "password": PASSWORD}, admin)
        except SystemExit:
            pass

    roster = call("GET", "/users?size=200", token=admin)["items"]
    for person in people:
        existing = next((user for user in roster if user["email"] == person["email"]), None)
        if existing:
            call("PUT", f"/users/{existing['id']}/roles", {"roles": person["roles"]}, admin)

    unit = post("/org-units", {"code": "OPS", "name": "Operaciones"}, admin)
    root = post("/positions", {"code": "OPS-DIR", "title": "Dirección de operaciones", "unitId": unit["id"], "singleHeadcount": True}, admin)
    gerencia = post("/positions", {"code": "OPS-GER", "title": "Gerencia de cuentas clave", "unitId": unit["id"], "parentPositionId": root["id"], "singleHeadcount": True}, admin)
    ejecutivo = post("/positions", {"code": "OPS-EJE", "title": "Ejecutivo de atención", "unitId": unit["id"], "parentPositionId": gerencia["id"], "singleHeadcount": False}, admin)
    analista = post("/positions", {"code": "OPS-ANA", "title": "Analista de datos", "unitId": unit["id"], "parentPositionId": gerencia["id"], "singleHeadcount": False}, admin)

    template_gerencia = post("/job-templates", {
        "name": "Gerencia de cuentas clave",
        "purpose": "Sostener y crecer las diez cuentas de mayor facturación del corredor norte",
        "description": "Responsable de la relación con las cuentas estratégicas, la renovación anual y el pronóstico mensual de ingresos.",
        "positionId": gerencia["id"],
        "salaryMin": "42000.0000",
        "salaryMax": "58000.0000",
        "responsibilities": ["Plan anual por cuenta", "Negociación de renovaciones", "Pronóstico mensual de ingresos"],
        "skills": [{"name": "CRM", "required": True}, {"name": "Inglés avanzado", "required": False}],
    }, admin)

    template_ejecutivo = post("/job-templates", {
        "name": "Ejecutivo de atención",
        "purpose": "Atender a los clientes del corredor norte con un tiempo de respuesta medido",
        "description": "Primer contacto para incidencias y solicitudes de servicio; registra cada caso en el CRM.",
        "positionId": ejecutivo["id"],
        "salaryMin": "18000.0000",
        "salaryMax": "24000.0000",
        "responsibilities": ["Atender el buzón de servicio", "Cerrar casos dentro del SLA"],
        "skills": [{"name": "Atención al cliente", "required": True}],
    }, admin)

    template_analista = post("/job-templates", {
        "name": "Analista de datos",
        "purpose": "Dar a operaciones sus números en el momento en que los necesita",
        "description": "Construye los tableros de operación y responde las preguntas de capacidad y demanda.",
        "positionId": analista["id"],
        "salaryMin": "25000.0000",
        "salaryMax": "34000.0000",
        "responsibilities": ["Tableros de capacidad", "Informe mensual de operación"],
        "skills": [{"name": "SQL", "required": True}],
    }, admin)

    # The checklist the contract screen reads: identification is owed, the address proof is optional.
    document_types = {row["key"]: row for row in call("GET", "/document-types", token=admin)}
    call("PUT", f"/job-templates/{template_ejecutivo['id']}/documents", {
        "documents": [
            {"documentTypeId": document_types["identification"]["id"], "required": True},
            {"documentTypeId": document_types["address_proof"]["id"], "required": False},
        ],
    }, admin)

    post("/employees", {"employeeNumber": "DEMO-001", "fullName": "Ana Ruvalcaba", "workEmail": "jefe@acme.test", "positionId": root["id"], "unitId": unit["id"], "hireDate": "2019-04-01"}, admin)
    bruno = post("/employees", {"employeeNumber": "DEMO-002", "fullName": "Bruno Salas", "workEmail": "bruno.salas@acme.test", "positionId": gerencia["id"], "unitId": unit["id"], "hireDate": "2021-08-16"}, admin)
    carla = post("/employees", {"employeeNumber": "DEMO-003", "fullName": "Carla Mena", "workEmail": "carla.mena@acme.test", "positionId": ejecutivo["id"], "unitId": unit["id"], "hireDate": "2023-02-01"}, admin)

    # A request on behalf of a report, raised while the chain above her still exists.
    ana = token("jefe@acme.test")
    on_behalf = post("/requests", {
        "kind": "new",
        "positionId": ejecutivo["id"],
        "templateId": template_ejecutivo["id"],
        "headcount": 1,
        "justification": "Segunda plaza de atención para el turno de la tarde, con la misma banda que la primera.",
        "budgetMonthly": "21000.0000",
        "fundingSource": "Presupuesto de operación",
        "onBehalfOfEmployeeId": carla["id"],
    }, ana)
    post(f"/requests/{on_behalf['id']}/submit", {}, admin)

    post(f"/employees/{bruno['id']}/terminate", {
        "kind": "voluntary",
        "date": "2026-11-14",
        "reason": "Renuncia voluntaria; se va a otra empresa del sector",
    }, admin)

    # A new position that walks the whole chain and ends published.
    new_request = post("/requests", {
        "kind": "new",
        "positionId": ejecutivo["id"],
        "templateId": template_ejecutivo["id"],
        "headcount": 2,
        "targetStartDate": "2027-01-15",
        "justification": "La operación creció con dos cuentas nuevas y el equipo de atención no da abasto en temporada alta.",
        "budgetMonthly": "42000.0000",
        "fundingSource": "Presupuesto de operación",
    }, admin)
    post(f"/requests/{new_request['id']}/submit", {}, admin)
    post(f"/requests/{new_request['id']}/decision", {"decision": "approved", "level": 1}, ana)
    post(f"/requests/{new_request['id']}/decision", {"decision": "approved", "level": 2}, token("direccion@acme.test"))

    vacancy = post(f"/requests/{new_request['id']}/vacancy", {}, admin)

    channels = [channel for channel in call("GET", "/publication-channels", token=admin) if channel["active"]][:3]
    addresses = [
        "https://www.linkedin.com/jobs/view/demo-ejecutivo",
        "https://mx.indeed.com/viewjob?jk=demo",
        "https://www.facebook.com/jobs/demo",
    ]
    costs = ["0.0000", "350.0000", "0.0000"]

    for index, channel in enumerate(channels):
        publication_template = post("/publication-templates", {
            "channelId": channel["id"],
            "name": f"Anuncio {channel['name']} · Ejecutivo",
            "titlePattern": "{puesto} en {unidad}",
            "bodyTemplate": "Buscamos {puesto} para {unidad}.\n\nBanda: {banda}.\n\n{responsabilidades}",
            "characterLimit": 1300,
            "sampleValues": {"puesto": "Ejecutivo de atención", "unidad": "Operaciones"},
        }, admin)

        post(f"/vacancies/{vacancy['id']}/channels", {
            "channelId": channel["id"],
            "publicationTemplateId": publication_template["id"],
        }, admin)
        post(f"/vacancies/{vacancy['id']}/publications", {
            "channelId": channel["id"],
            "url": addresses[index],
            "cost": costs[index],
        }, admin)

    # A replacement waiting for its first approval, and a draft nobody sent.
    replacement = post("/requests", {
        "kind": "replacement",
        "templateId": template_gerencia["id"],
        "replacesEmployeeId": bruno["id"],
        "justification": "La gerencia de cuentas clave quedó vacante y sostiene el 38 % de la facturación anual.",
        "budgetMonthly": "52000.0000",
        "fundingSource": "Presupuesto de operación",
    }, admin)
    post(f"/requests/{replacement['id']}/submit", {}, admin)

    post("/requests", {
        "kind": "new",
        "positionId": analista["id"],
        "templateId": template_analista["id"],
        "headcount": 1,
        "justification": "Operaciones decide hoy con hojas de cálculo de hace tres semanas; hace falta alguien que las mantenga.",
        "budgetMonthly": "30000.0000",
        "fundingSource": "Presupuesto de operación",
    }, admin)

    # Four CVs: one becomes a candidate in Recepción, one is screened and moved to Filtro, one is
    # rejected with a reason, and the re-send of the first stays in the queue as duplicate.
    recruiter = token("reclutador@acme.test")
    cv = b"%PDF-1.4\n% Cantera demo CV\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n"
    intake_ivan = upload("/intakes/upload", "cv-ivan-pardo.pdf", cv, recruiter)
    upload("/intakes/upload", "cv-ivan-pardo-otra-vez.pdf", cv, recruiter)
    intake_lucia = upload(
        "/intakes/upload",
        "cv-lucia-mena.pdf",
        b"%PDF-1.4\n% Cantera demo CV Lucia\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n",
        recruiter,
    )
    intake_diego = upload(
        "/intakes/upload",
        "cv-diego-salas.pdf",
        b"%PDF-1.4\n% Cantera demo CV Diego\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n",
        recruiter,
    )
    intake_maria = upload(
        "/intakes/upload",
        "cv-maria-nunez.pdf",
        b"%PDF-1.4\n% Cantera demo CV Maria\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n",
        recruiter,
    )

    general_questionnaire = post("/questionnaires", {
        "name": "Cuestionario general de ingreso",
        "scope": "general",
        "questions": [
            {"code": "auto", "orderNo": 1, "kind": "yes_no", "prompt": "¿Tienes auto propio?", "required": True},
            {
                "code": "licencia", "orderNo": 2, "kind": "text", "required": False,
                "prompt": "¿Qué licencia de conducir tienes?",
                "condition": {"dependsOnCode": "auto", "operator": "equals", "value": True},
            },
            {
                "code": "licencia_vigente", "orderNo": 3, "kind": "yes_no", "required": True, "knockout": True,
                "prompt": "¿Tu licencia de conducir está vigente?",
                "expectedValue": False,
            },
            {
                "code": "disponibilidad", "orderNo": 4, "kind": "yes_no", "required": True, "redFlag": True,
                "prompt": "¿Puedes viajar entre semana?",
                "expectedValue": False,
            },
        ],
    }, admin)

    job_questionnaire = post("/questionnaires", {
        "name": "Preguntas del puesto · Ejecutivo de atención",
        "scope": "job",
        "jobTemplateId": template_ejecutivo["id"],
        "questions": [
            {
                "code": "experiencia", "orderNo": 1, "kind": "number", "required": True,
                "prompt": "Años de experiencia atendiendo clientes",
            },
        ],
    }, admin)

    call("PUT", f"/vacancies/{vacancy['id']}/questionnaires", {
        "generalQuestionnaireId": general_questionnaire["id"],
        "jobQuestionnaireId": job_questionnaire["id"],
    }, admin)

    channel = channels[0]

    def hire(intake, full_name, email):
        post(f"/intakes/{intake['id']}/route", {"vacancyId": vacancy["id"], "channelId": channel["id"]}, recruiter)
        return post("/candidates", {
            "intakeId": intake["id"],
            "fullName": full_name,
            "email": email,
            "noticeVersion": "2026-01",
            "consentAccepted": True,
        }, recruiter)

    ivan = hire(intake_ivan, "Iván Pardo", "ivan.pardo@example.test")
    lucia = hire(intake_lucia, "Lucía Mena", "lucia.mena@example.test")
    diego = hire(intake_diego, "Diego Salas", "diego.salas@example.test")
    maria = hire(intake_maria, "María Núñez", "maria.nunez@example.test")

    def move(application_id, stage_key):
        pipeline = call("GET", f"/vacancies/{vacancy['id']}/pipeline", token=recruiter)
        stage = next(item for item in pipeline["stages"] if item["key"] == stage_key)
        post(f"/applications/{application_id}/move", {"toStageId": stage["stageId"]}, recruiter)

    answers = [
        {"code": "auto", "value": True},
        {"code": "licencia", "value": "A"},
        {"code": "licencia_vigente", "value": True},
        {"code": "disponibilidad", "value": True},
        {"code": "experiencia", "value": 4},
    ]

    post(f"/applications/{lucia['applicationId']}/screen", {
        "answers": answers,
        "summary": "Cumple los requisitos y tiene experiencia atendiendo cuentas del corredor norte.",
        "notes": ["Confirmar referencias laborales por teléfono."],
    }, recruiter)

    post(f"/applications/{maria['applicationId']}/screen", {
        "answers": answers,
        "summary": "Perfil correcto; menos experiencia pero buena referencia del sector.",
    }, recruiter)

    post(f"/applications/{diego['applicationId']}/reject", {"reasonCode": "no_response"}, recruiter)

    move(lucia["applicationId"], "screening")
    move(lucia["applicationId"], "interview")
    move(lucia["applicationId"], "finalist")

    move(maria["applicationId"], "screening")
    move(maria["applicationId"], "interview")
    move(maria["applicationId"], "finalist")

    # The closing slice: Lucía has an accepted offer and her identification on file; María is
    # waiting for an offer and owes the required document, which the contract screen names.
    offer = post(f"/applications/{lucia['applicationId']}/offer", {
        "startDate": "2027-02-01",
        "contractType": "permanent",
        "benefits": "Seguro de gastos médicos mayores y vales de despensa.",
    }, recruiter)
    post(f"/offers/{offer['id']}/extend", {}, recruiter)
    post(f"/offers/{offer['id']}/response", {
        "response": "accepted",
        "evidence": "Correo de Lucía del 2 de diciembre aceptando la oferta.",
    }, recruiter)

    upload(
        f"/applications/{lucia['applicationId']}/documents?documentTypeId={document_types['identification']['id']}",
        "identificacion-lucia-mena.pdf",
        b"%PDF-1.4\n% Cantera demo identification Lucia\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n",
        recruiter,
    )

    admin_id = next(user["id"] for user in roster if user["email"] == "admin@acme.test")
    recruiter_id = next(user["id"] for user in roster if user["email"] == "reclutador@acme.test")

    def interview(application_id, when, panel, reviewer, scores, recommendation="hire", comment=None):
        scheduled = post(f"/applications/{application_id}/interviews", {
            "scheduledAt": when,
            "durationMin": 45,
            "mode": "video",
            "location": "https://meet.example.test/entrevista",
            "panel": panel,
        }, recruiter)
        post(f"/interviews/{scheduled['id']}/feedback", {
            "scores": scores,
            "recommendation": recommendation,
            "comment": comment,
        }, reviewer)
        return scheduled

    interview(
        lucia["applicationId"], "2026-12-21T15:00:00Z", [recruiter_id, admin_id], recruiter,
        {"technical": 5, "problem_solving": 4, "communication": 4, "collaboration": 4, "ownership": 5},
        comment="Sólida en cuentas clave y buena comunicación con el cliente.",
    )
    interview(
        lucia["applicationId"], "2026-12-21T17:00:00Z", [admin_id], admin,
        {"technical": 4, "problem_solving": 4, "communication": 4, "collaboration": 4, "ownership": 4},
        comment="Cumple el perfil; confirmaría referencias.",
    )
    interview(
        maria["applicationId"], "2026-12-22T16:00:00Z", [recruiter_id], recruiter,
        {"technical": 3, "problem_solving": 3, "communication": 4, "collaboration": 3, "ownership": 3},
        recommendation="undecided",
        comment="Buena actitud; falta profundidad técnica.",
    )

    print(f"unit={unit['id']}")
    print(f"vacancy={vacancy['id']}")
    print(f"approved-and-published={new_request['id']}")
    print(f"replacement-pending={replacement['id']}")
    print(f"on-behalf-pending={on_behalf['id']}")
    print(f"candidate-in-recepcion={ivan['id']}")
    print(f"candidate-in-finalista={lucia['id']}")
    print(f"candidate-finalist-two={maria['id']}")
    print(f"application-lucia={lucia['applicationId']}")
    print(f"application-maria={maria['applicationId']}")
    print(f"offer-lucia={offer['id']}")


if __name__ == "__main__":
    sys.exit(main())
