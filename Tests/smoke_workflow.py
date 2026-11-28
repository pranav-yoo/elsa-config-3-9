"""End-to-end smoke test for configured ticket workflows.

Runs against a live API backed by PostgreSQL and creates its own users with a random suffix.
    python Tests/smoke_workflow.py [--attributes]
Environment: ILWORKFLOW_BASE_URL (default http://localhost:5000), ILWORKFLOW_ADMIN_PASSWORD (default "password").
"""
import os, sys, time, uuid
import requests

BASE = os.environ.get("ILWORKFLOW_BASE_URL", "http://localhost:5000").rstrip("/")
PW = "Password123!"
ATTRS = "--attributes" in sys.argv
S = requests.Session()
results = []


def check(name, cond, detail=""):
    results.append((name, bool(cond)))
    print(("PASS " if cond else "FAIL ") + name + ("" if cond else f"  -> {detail}"))


def call(method, path, token=None, body=None, expect=None):
    h = {"Authorization": f"Bearer {token}"} if token else {}
    r = S.request(method, BASE + path, json=body, headers=h)
    if expect is not None and r.status_code != expect:
        print(f"   !! {method} {path} -> {r.status_code} (expected {expect}): {r.text[:400]}")
    try:
        return r.status_code, r.json()
    except ValueError:
        return r.status_code, r.text


def login(user, pw=PW):
    code, body = call("POST", "/elsa/api/identity/login", body={"username": user, "password": pw}, expect=200)
    return body["accessToken"]


admin = login("admin", os.environ.get("ILWORKFLOW_ADMIN_PASSWORD", "password"))
roles = {
    "Approver": ["user-tasks:view", "user-tasks:claim", "user-tasks:complete", "workflows/instances:view"],
    "Requester": ["user-tasks:view", "user-tasks:complete", "workflows/definitions:view", "workflows/definitions:execute", "workflows/instances:view"],
    "Configurator": ["workflows/definitions:*", "workflows/instances:view"],
    "workflow_supervisor": ["user-tasks:view", "user-tasks:assign", "workflows/instances:view"],
}
for rid, perms in roles.items():
    call("POST", "/elsa/api/identity/roles", admin, {"id": rid, "name": rid, "permissions": perms})

run = uuid.uuid4().hex[:6]
ids = {}
for name, role in [("requester", "Requester"), ("configurator", "Configurator"), ("alice", "Approver"), ("amy", "Approver"),
                   ("bob", "Approver"), ("clara", "Approver"), ("dan", "Approver"), ("pia", "Approver"), ("quinn", "Approver"),
                   ("sam", "workflow_supervisor")]:
    uname = f"smoke-{name}-{run}"
    code, body = call("POST", "/elsa/api/identity/users", admin, {"name": uname, "password": PW, "roles": [role]}, expect=200)
    ids[name] = body["id"]
tok = {n: login(f"smoke-{n}-{run}") for n in ids}


def dest(d):
    """"End" or "Correction:A" / "Stage:B" -> a destination object."""
    kind, _, key = d.partition(":")
    return {"kind": kind, **({"stage_key": key} if key else {})}


def action(key, *dests, reason=False):
    a = {"key": key, "label": key.title(), "destinations": [dest(d) for d in dests]}
    if reason:
        a["require_reason"] = True
    return a


def stage(key, policy, members, actions, **extra):
    s = {"key": key, "title": f"{key} review", "assignment": {"policy": policy, "members": [ids[m] for m in members]}, "actions": actions}
    s.update(extra)
    return s


def save(defn, setup, token=None, expect=200):
    code, body = call("POST", "/api/workflow-configurations", token or tok["configurator"],
                      {"workflow_definition_id": defn, "configuration": setup}, expect=expect)
    return code, body


def publish(defn, version):
    return call("POST", f"/api/workflow-configurations/{defn}/versions/{version}/publish", tok["configurator"], expect=200)


def wait_task(instance, user, scope="assigned", tries=40):
    for _ in range(tries):
        code, body = call("GET", f"/elsa/api/user-tasks?scope={scope}&workflowInstanceId={instance}", tok[user])
        items = [t for t in (body.get("items", []) if isinstance(body, dict) else []) if t["status"] in ("Assigned", "Available", "Unassigned")]
        if items:
            return items[0]
        time.sleep(0.25)
    return None


def detail(task_id, user):
    return call("GET", f"/elsa/api/user-tasks/{task_id}", tok[user])[1]


def complete(task_id, user, key, data=None, expect=None):
    d = detail(task_id, user)
    return call("POST", f"/elsa/api/user-tasks/{task_id}/complete", tok[user],
                {"expectedRevision": d["revision"], "operationId": str(uuid.uuid4()), "actionKey": key, "data": data or {}}, expect=expect)


def claim(task_id, user):
    d = detail(task_id, user)
    return call("POST", f"/elsa/api/user-tasks/{task_id}/claim", tok[user],
                {"expectedRevision": d["revision"], "operationId": str(uuid.uuid4())}, expect=None)


def finished(instance, tries=40):
    """Waits until the workflow instance is Finished and returns its output (lastDecision is the result)."""
    for _ in range(tries):
        code, body = call("GET", f"/elsa/api/workflow-instances/{instance}", tok["requester"])
        state = body.get("workflowState") or {} if isinstance(body, dict) else {}
        if state.get("status") == "Finished":
            return state.get("output", {})
        time.sleep(0.25)
    return {}


def task_status(task_id, user):
    return detail(task_id, user).get("status")


def start(defn, attributes=None, expect=200):
    code, body = call("POST", f"/elsa/api/workflow-definitions/{defn}/execute", tok["requester"],
                      {"correlationId": "SMOKE-" + uuid.uuid4().hex[:8], "input": {"attributes": attributes or {}}}, expect=expect)
    return code, body


# ---------- configuration ----------
defn = f"smoke-expense-{run}"
setup = {
    "name": "Smoke expense",
    "start_stage": "A",
    "supervisors": [ids["sam"]],
    "stages": [
        stage("A", "Bucket", ["alice", "amy"], [action("APPROVE", "Stage:B"), action("REJECT", "Correction:A", reason=True)]),
        stage("B", "Bucket", ["bob"], [action("APPROVE", "Stage:D"), action("REJECT", "Stage:A", reason=True),
                                        action("REFER_UW", "Stage:C", reason=True)]),
        stage("C", "Bucket", ["clara"], [action("APPROVE", "Stage:D"), action("REJECT", "End", reason=True)]),
        stage("D", "Specific", ["dan"], [action("APPROVE", "End"), action("REJECT", "Correction:D", reason=True)]),
    ],
}
code, body = save(defn, setup)
check("create configuration", code == 200, body)
version = body["data"]["workflow_version"]
bad = {**setup, "start_stage": "ZZ"}
check("invalid start stage -> 400", save(defn + "-bad", bad, expect=400)[0] == 400)
code, body = publish(defn, version)
check("publish", code == 200 and body["data"]["is_published"], body)

# ---------- happy path with a custom action ----------
code, body = start(defn, {"claimAmount": 6000} if ATTRS else None)
check("execute", code == 200, body)
inst = body["workflowState"]["id"]
t = wait_task(inst, "alice", "available")
check("A task available to bucket", t is not None)
claim(t["id"], "alice")
check("A approve", complete(t["id"], "alice", "APPROVE", {"comment": "ok"})[0] in (200, 202))
t = wait_task(inst, "bob")
check("B auto-assigned (single member bucket)", t is not None)
r = complete(t["id"], "bob", "REFER_UW"); check("custom action without reason -> rejected", r[0] in (400, 422))
r = complete(t["id"], "bob", "NOPE"); check("unknown action -> rejected", r[0] in (400, 422))
check("B REFER_UW", complete(t["id"], "bob", "REFER_UW", {"reason": "big"})[0] in (200, 202))
t = wait_task(inst, "clara")
check("C reached via custom action", t is not None)
complete(t["id"], "clara", "APPROVE")
t = wait_task(inst, "dan")
check("D specific assignee", t is not None)
complete(t["id"], "dan", "REJECT", {"reason": "fix"})
t = wait_task(inst, "requester")
check("D reject -> requester correction", t is not None)
check("resubmit", complete(t["id"], "requester", "RESUBMIT", {"attributes": {}})[0] in (200, 202))
t = wait_task(inst, "dan")
check("correction returns to D", t is not None)
complete(t["id"], "dan", "APPROVE")
out = finished(inst)
check("ticket finished with APPROVE", out.get("lastDecision") == "APPROVE", out)
check("attribute revision incremented", str(out.get("attributeRevision")) == "2", out)
if ATTRS:
    hist = out.get("attributeHistory")
    hist = hist.get("$values", hist) if isinstance(hist, dict) else hist
    check("submitted attributes kept in history", hist and hist[0]["attributes"].get("claimAmount") == 6000, hist)

# ---------- rejection to terminal ----------
code, body = start(defn)
inst = body["workflowState"]["id"]
t = wait_task(inst, "alice", "available"); claim(t["id"], "alice"); complete(t["id"], "alice", "APPROVE")
t = wait_task(inst, "bob"); complete(t["id"], "bob", "REFER_UW", {"reason": "r"})
t = wait_task(inst, "clara"); complete(t["id"], "clara", "REJECT", {"reason": "no"})
check("C reject -> ticket ends with REJECT", finished(inst).get("lastDecision") == "REJECT")

# ---------- parallel fork / join ----------
def fork_setup(name, join, branch_actions):
    return {"name": name, "start_stage": "P", "stages": [
        stage("P", "Specific", ["pia"], [action("SEND", "Stage:Q", "Stage:R")]),
        stage("Q", "Specific", ["quinn"], branch_actions()),
        stage("R", "Specific", ["clara"], branch_actions()),
        stage("J", "Specific", ["dan"], [action("APPROVE", "End")], join=join),
    ]}


def deploy(name, setup):
    code, body = save(name, setup); check(f"{name} config", code == 200, body)
    publish(name, body["data"]["workflow_version"])
    code, body = start(name)
    inst = body["workflowState"]["id"]
    t = wait_task(inst, "pia"); complete(t["id"], "pia", "SEND")
    return inst, wait_task(inst, "quinn"), wait_task(inst, "clara")


both = lambda: [action("APPROVE", "Stage:J"), action("REJECT", "End", reason=True)]
approve_only = lambda: [action("APPROVE", "Stage:J")]

# wait ALL: the join opens only after both branches approved
inst, tq, tr = deploy(f"smoke-all-{run}", fork_setup("Wait all", "All", both))
check("fork opens both branch tasks", tq is not None and tr is not None)
complete(tq["id"], "quinn", "APPROVE")
time.sleep(1)
check("wait ALL: join stays closed after one approval", wait_task(inst, "dan", tries=4) is None)
complete(tr["id"], "clara", "APPROVE")
tj = wait_task(inst, "dan"); check("wait ALL: join opens after the last approval", tj is not None)
complete(tj["id"], "dan", "APPROVE")
check("wait ALL: ticket finished", finished(inst).get("lastDecision") == "APPROVE")

# wait ALL, fail fast: one REJECT ends the ticket and the other task is closed right away
inst, tq, tr = deploy(f"smoke-allrej-{run}", fork_setup("Wait all reject", "All", both))
complete(tq["id"], "quinn", "REJECT", {"reason": "no"})
check("fail fast: ticket finished by REJECT", finished(inst).get("lastDecision") == "REJECT")
check("fail fast: sibling task closed immediately", task_status(tr["id"], "clara") not in ("Assigned", "Available", "Unassigned"), task_status(tr["id"], "clara"))

# wait ANY: the first approval opens the join and the other task is closed right away
inst, tq, tr = deploy(f"smoke-any-{run}", fork_setup("Wait any", "Any", approve_only))
complete(tr["id"], "clara", "APPROVE")
tj = wait_task(inst, "dan"); check("wait ANY: join opens after the first approval", tj is not None)
check("wait ANY: sibling task closed immediately", task_status(tq["id"], "quinn") not in ("Assigned", "Available", "Unassigned"), task_status(tq["id"], "quinn"))
complete(tj["id"], "dan", "APPROVE")
check("wait ANY: ticket finished", finished(inst).get("lastDecision") == "APPROVE")

failed = [n for n, ok in results if not ok]
print(f"\n{len(results) - len(failed)}/{len(results)} passed")
sys.exit(1 if failed else 0)
