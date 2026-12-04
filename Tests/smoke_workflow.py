"""End-to-end smoke test for configured ticket workflows.

Runs against a live API backed by PostgreSQL and creates its own users with a random suffix.
    python Tests/smoke_workflow.py [--attributes]
Environment: ILWORKFLOW_BASE_URL (default http://localhost:5000), ILWORKFLOW_ADMIN_PASSWORD (default "password").
"""
import json, os, sys, time, uuid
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
# The five roles (a user has exactly one); created through our roles API if missing. rid[name] = the role's id.
roles = {
    "Requester": ["workflows/definitions:view", "workflows/definitions:execute", "workflows/instances:view", "user-tasks:view", "user-tasks:complete"],
    "Viewer": ["workflows/instances:view", "user-tasks:view"],
    "Agent": ["workflows/definitions:view", "workflows/definitions:execute", "workflows/instances:view", "user-tasks:view", "user-tasks:claim", "user-tasks:complete"],
    "Supervisor": ["workflows/instances:view", "user-tasks:view", "user-tasks:assign", "user-tasks:cancel", "user-tasks:update"],
    "Configurator": ["*"],
}
existing = {r["name"]: r["id"] for r in (call("GET", "/api/v1/roles", admin)[1].get("data") or [])}
rid = {}
for name, perms in roles.items():
    rid[name] = existing.get(name) or call("POST", "/api/v1/roles", admin, {"name": name, "permissions": perms}, expect=200)[1]["data"]["id"]

run = uuid.uuid4().hex[:6]
ids = {}
for name, role in [("requester", "Requester"), ("configurator", "Configurator"), ("alice", "Agent"), ("amy", "Agent"),
                   ("bob", "Agent"), ("clara", "Agent"), ("dan", "Agent"), ("pia", "Agent"), ("quinn", "Agent"),
                   ("sam", "Supervisor")]:
    uname = f"smoke-{name}-{run}"
    code, body = call("POST", "/elsa/api/identity/users", admin, {"name": uname, "password": PW, "roles": [rid[role]]}, expect=200)
    ids[name] = body["id"]
tok = {n: login(f"smoke-{n}-{run}") for n in ids}

# Configurations name groups, never users: every smoke user gets a group of their own (gid[name]).
gid = {}


def new_group(name):
    code, body = call("POST", "/api/v1/groups", tok["configurator"], {"name": f"smoke-{name}-{run}", "add_users": [ids[name]]}, expect=200)
    gid[name] = body["data"]["id"]


for name in ids:
    new_group(name)


def route(*dests):
    """"End", "Correction:A", "Stage:B" or several "Stage:X" (a fork) -> {"kind", "stage_keys"}."""
    kind = dests[0].partition(":")[0]
    keys = [d.partition(":")[2] for d in dests if ":" in d]
    return {"kind": kind, **({"stage_keys": keys} if keys else {})}


def action(key, *dests, reason=False, rules=None):
    a = {"action_key": key, "action_label": key.title(), **route(*dests)}
    if reason:
        a["require_reason"] = True
    if rules:
        a["rules"] = rules
    return a


def stage(key, policy, members, actions, rules=None, **extra):
    assignment = {"policy": policy, "groups": [gid[m] for m in members], **({"rules": rules} if rules else {})}
    s = {"stage_key": key, "stage_title": f"{key} review", "assignment": assignment, "actions": actions}
    s.update(extra)
    return s


def when(attribute, operator, value, or_group=None):
    return {"attribute": attribute, "operator": operator, "value": value, **({"or_group": or_group} if or_group else {})}


def save(defn, setup, token=None, expect=200):
    code, body = call("POST", "/api/v1/workflow-configurations", token or tok["configurator"],
                      {"workflow_definition_id": defn, "configuration": setup}, expect=expect)
    return code, body


def publish(defn, version):
    return call("POST", f"/api/v1/workflow-configurations/{defn}/versions/{version}/publish", tok["configurator"], expect=200)


def find_task(instance, user, scope):
    code, body = call("GET", f"/api/v1/tasks?scope={scope}&workflow_instance_id={instance}", tok[user])
    items = [t for t in ((body.get("data") or {}).get("items", []) if isinstance(body, dict) else []) if t["status"] in ("Assigned", "Available", "Unassigned")]
    return items[0] if items else None


def wait_task(instance, user, scope="assigned", tries=40):
    """The user's open task. With scope "assigned": a task assigned to them, or else one from their group's pool,
    which they claim first (as a group member would). Any other scope only looks, it never claims."""
    for _ in range(tries):
        task = find_task(instance, user, scope)
        if task is None and scope == "assigned":
            task = find_task(instance, user, "available")
            if task is not None:
                claim(task["id"], user)
        if task:
            return task
        time.sleep(0.25)
    return None


def detail(task_id, user):
    body = call("GET", f"/api/v1/tasks/{task_id}", tok[user])[1]
    return (body.get("data") or {}) if isinstance(body, dict) else {}


def complete(task_id, user, key, data=None, expect=None):
    d = detail(task_id, user)
    return call("POST", f"/api/v1/tasks/{task_id}/complete", tok[user],
                {"expected_revision": d["revision"], "operation_id": str(uuid.uuid4()), "action_key": key, "data": data or {}}, expect=expect)


def claim(task_id, user):
    d = detail(task_id, user)
    return call("POST", f"/api/v1/tasks/{task_id}/claim", tok[user],
                {"expected_revision": d["revision"], "operation_id": str(uuid.uuid4())}, expect=None)


def finished(instance, tries=40):
    """Waits until the workflow instance is Finished and returns the ticket (last_decision is the result)."""
    for _ in range(tries):
        code, body = call("GET", f"/api/v1/tickets/{instance}", tok["requester"])
        ticket = (body.get("data") or {}) if isinstance(body, dict) else {}
        if ticket.get("status") == "Finished":
            return ticket
        time.sleep(0.25)
    return {}


def task_status(task_id, user):
    return detail(task_id, user).get("status")


def start(defn, attributes=None, expect=200):
    code, body = call("POST", "/api/v1/tickets", tok["requester"],
                      {"workflow_definition_id": defn, "correlation_id": "SMOKE-" + uuid.uuid4().hex[:8], "attributes": attributes or {}}, expect=expect)
    return code, body


# ---------- configuration ----------
defn = f"smoke-expense-{run}"
setup = {
    "start_stage": "A",
    "attributes": [{"key": "claimAmount", "type": "Number"}],
    "monitor_groups": [gid["sam"]],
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
inst = body["data"]["id"]
t = wait_task(inst, "alice", "available")
check("A task available to bucket", t is not None)
claim(t["id"], "alice")
check("A approve", complete(t["id"], "alice", "APPROVE", {"comment": "ok"})[0] in (200, 202))
t = wait_task(inst, "bob")
check("B reaches bob's group and he claims it", t is not None)
r = complete(t["id"], "bob", "REFER_UW"); check("custom action without reason -> 400 with the reason", r[0] == 400 and "requires a reason" in json.dumps(r[1]), r)
r = complete(t["id"], "bob", "NOPE"); check("unknown action -> rejected", r[0] in (400, 422), r)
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
check("ticket finished with APPROVE", out.get("last_decision") == "APPROVE", out)
check("attribute revision incremented", str(out.get("attribute_revision")) == "2", out)
if ATTRS:
    hist = out.get("attribute_history")
    hist = hist.get("$values", hist) if isinstance(hist, dict) else hist
    check("submitted attributes kept in history", hist and hist[0]["attributes"].get("claimAmount") == 6000, hist)

# ---------- rejection to terminal ----------
code, body = start(defn)
inst = body["data"]["id"]
t = wait_task(inst, "alice", "available"); claim(t["id"], "alice"); complete(t["id"], "alice", "APPROVE")
t = wait_task(inst, "bob"); complete(t["id"], "bob", "REFER_UW", {"reason": "r"})
t = wait_task(inst, "clara"); complete(t["id"], "clara", "REJECT", {"reason": "no"})
check("C reject -> ticket ends with REJECT", finished(inst).get("last_decision") == "REJECT")

# ---------- parallel fork / join ----------
def fork_setup(name, join, branch_actions):
    return {"start_stage": "P", "stages": [
        stage("P", "Specific", ["pia"], [action("SEND", "Stage:Q", "Stage:R")]),
        stage("Q", "Specific", ["quinn"], branch_actions()),
        stage("R", "Specific", ["clara"], branch_actions()),
        stage("J", "Specific", ["dan"], [action("APPROVE", "End")], join=join),
    ]}


def deploy(name, setup):
    code, body = save(name, setup); check(f"{name} config", code == 200, body)
    publish(name, body["data"]["workflow_version"])
    code, body = start(name)
    inst = body["data"]["id"]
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
check("wait ALL: ticket finished", finished(inst).get("last_decision") == "APPROVE")

# wait ALL, fail fast: one REJECT ends the ticket and the other task is closed right away
inst, tq, tr = deploy(f"smoke-allrej-{run}", fork_setup("Wait all reject", "All", both))
complete(tq["id"], "quinn", "REJECT", {"reason": "no"})
check("fail fast: ticket finished by REJECT", finished(inst).get("last_decision") == "REJECT")
check("fail fast: sibling task closed immediately", task_status(tr["id"], "clara") not in ("Assigned", "Available", "Unassigned"), task_status(tr["id"], "clara"))

# wait ANY: the first approval opens the join and the other task is closed right away
inst, tq, tr = deploy(f"smoke-any-{run}", fork_setup("Wait any", "Any", approve_only))
complete(tr["id"], "clara", "APPROVE")
tj = wait_task(inst, "dan"); check("wait ANY: join opens after the first approval", tj is not None)
check("wait ANY: sibling task closed immediately", task_status(tq["id"], "quinn") not in ("Assigned", "Available", "Unassigned"), task_status(tq["id"], "quinn"))
complete(tj["id"], "dan", "APPROVE")
check("wait ANY: ticket finished", finished(inst).get("last_decision") == "APPROVE")

# ---------- assignment policies and per-action deny ----------
def new_user(name):
    code, body = call("POST", "/elsa/api/identity/users", admin, {"name": f"smoke-{name}-{run}", "password": PW, "roles": [rid["Agent"]]}, expect=200)
    ids[name] = body["id"]; tok[name] = login(f"smoke-{name}-{run}")
    new_group(name)


def assigned_to(instance):
    """The user (by short name) the instance's open task is assigned to."""
    for u in ("rr1", "rr2", "rr3", "rr4", "ll1", "ll2", "d1", "d2", "v1"):
        code, body = call("GET", f"/api/v1/tasks?scope=assigned&status=Assigned&workflow_instance_id={instance}", tok[u])
        if isinstance(body, dict) and (body.get("data") or {}).get("items"):
            return u
    return None


def policy_stage(policy, members):
    return {"start_stage": "A",
            "stages": [stage("A", policy, members, [action("APPROVE", "End"), action("REJECT", "End", reason=True)])]}


for n in ("rr1", "rr2", "rr3", "rr4", "ll1", "ll2", "d1", "d2", "v1", "v2"):
    new_user(n)

rr = f"smoke-rr-{run}"
code, body = save(rr, policy_stage("RoundRobin", ["rr1", "rr2", "rr3"])); publish(rr, body["data"]["workflow_version"])
owners = []
for _ in range(6):
    code, body = start(rr); inst = body["data"]["id"]
    for _ in range(40):
        who = assigned_to(inst)
        if who: break
        time.sleep(0.25)
    owners.append(who)
# Turns go to the members of all the stage's groups together, in user-id order.
in_turn = sorted(["rr1", "rr2", "rr3"], key=lambda name: ids[name])
check("round robin takes turns in user-id order and loops", owners == in_turn * 2, (owners, in_turn))

# Released auto-assigned task: hidden from the other members while assigned, offered to all of them after release.
owner, other = owners[-1], next(name for name in in_turn if name != owners[-1])
t = wait_task(inst, owner)
check("assigned round-robin task is not offered to other members", wait_task(inst, other, "available", tries=4) is None)
d = detail(t["id"], owner)
check("auto-assigned owner has a display name", (d.get("assignee") or {}).get("display_name") == f"smoke-{owner}-{run}", d.get("assignee"))
code, _ = call("POST", f"/api/v1/tasks/{t['id']}/release", tok[owner], {"expected_revision": d["revision"], "operation_id": str(uuid.uuid4())})
check("owner can release an auto-assigned task", code in (200, 202), code)
check("released task is offered to the other members", wait_task(inst, other, "available") is not None)
claim(t["id"], other)
check("another member can claim the released task", assigned_to(inst) == other, assigned_to(inst))
d = detail(t["id"], other)
call("POST", f"/api/v1/tasks/{t['id']}/assign", admin, {"user_id": ids["rr1"], "reason": "rebalance", "expected_revision": d["revision"], "operation_id": str(uuid.uuid4())})
check("reassigned owner has a display name", (detail(t["id"], "rr1").get("assignee") or {}).get("display_name") == f"smoke-rr1-{run}", detail(t["id"], "rr1").get("assignee"))

# Six tickets at the same moment: each is assigned to a member (same-instant tickets may share a member; accepted trade-off).
import concurrent.futures
rrc = f"smoke-rrc-{run}"
code, body = save(rrc, policy_stage("RoundRobin", ["rr1", "rr2", "rr3"])); publish(rrc, body["data"]["workflow_version"])
with concurrent.futures.ThreadPoolExecutor(6) as pool:
    burst = [b["data"]["id"] for _, b in pool.map(lambda _: start(rrc), range(6))]
burst_owners = []
for inst in burst:
    for _ in range(40):
        who = assigned_to(inst)
        if who: break
        time.sleep(0.25)
    burst_owners.append(who)
check("round robin under concurrency assigns every ticket", all(o in ("rr1", "rr2", "rr3") for o in burst_owners), burst_owners)

# BestAvailable: rr1 still has two open round-robin tasks, rr4 has none, so rr4 is picked until its open tasks catch up.
ba = f"smoke-ba-{run}"
code, body = save(ba, policy_stage("BestAvailable", ["rr1", "rr4"])); publish(ba, body["data"]["workflow_version"])
ba_owners = []
for _ in range(2):
    code, body = start(ba); inst = body["data"]["id"]
    for _ in range(40):
        who = assigned_to(inst)
        if who: break
        time.sleep(0.25)
    ba_owners.append(who)
check("best available picks the member with the fewest open tasks", ba_owners == ["rr4", "rr4"], ba_owners)

ll = f"smoke-ll-{run}"
code, body = save(ll, policy_stage("BestAvailable", ["ll1", "ll2"])); publish(ll, body["data"]["workflow_version"])
insts = []
for _ in range(2):
    code, body = start(ll); insts.append(body["data"]["id"]); time.sleep(0.8)
first = [assigned_to(i) for i in insts]
check("best available spreads two tickets over two members", sorted(first) == ["ll1", "ll2"], first)
busy_done = insts[first.index("ll2")]
t = wait_task(busy_done, "ll2"); complete(t["id"], "ll2", "APPROVE")
finished(busy_done)
code, body = start(ll); third = body["data"]["id"]
for _ in range(40):
    who = assigned_to(third)
    if who: break
    time.sleep(0.25)
check("best available picks the member whose work was finished", who == "ll2", who)

# Specific with rules: amount > 5000 is assigned straight to d2 (a member of the stage groups); anything else goes to the pool.
ar = f"smoke-assign-rules-{run}"
code, body = save(ar, {"start_stage": "A", "attributes": [{"key": "amount", "type": "Number", "required": True}], "stages": [
    stage("A", "Specific", ["d1", "v1", "d2"], [action("APPROVE", "End")], rules=[{"conditions": [when("amount", "GreaterThan", 5000)], "assign_to": ids["d2"]}],
          stage_description="Check the receipts.")]})
check("specific with rules saves", code == 200, body)
publish(ar, body["data"]["workflow_version"])
code, body = start(ar, {"amount": 9000}); inst = body["data"]["id"]
t = None
for _ in range(40):  # d2 must be the assignee without claiming it
    t = find_task(inst, "d2", "assigned")
    if t: break
    time.sleep(0.25)
check("matching assignment rule assigns its user", t is not None and assigned_to(inst) == "d2", assigned_to(inst))
check("stage_description is the task summary", t is not None and t.get("summary") == "Check the receipts.", t and t.get("summary"))
code, body = start(ar, {"amount": 10}); inst = body["data"]["id"]
check("no matching rule puts the task in the members pool",
      wait_task(inst, "d1", "available") is not None and wait_task(inst, "v1", "available") is not None and assigned_to(inst) is None)

# Action rules: APPROVE normally ends; amount >= 10000 (or a "vip" ticket) goes to stage B first.
rt = f"smoke-route-rules-{run}"
big = {"conditions": [when("amount", "GreaterThanOrEqual", 10000, 1), when("vip", "Equals", True, 1)], **route("Stage:B")}
code, body = save(rt, {"start_stage": "A", "attributes": [{"key": "amount", "type": "Number"}, {"key": "vip", "type": "Boolean"}], "stages": [
    stage("A", "Specific", ["d1"], [action("APPROVE", "End", rules=[big])]),
    stage("B", "Specific", ["d2"], [action("APPROVE", "End")])]})
check("action rules save", code == 200, body)
publish(rt, body["data"]["workflow_version"])
code, body = start(rt, {"amount": 12000}); inst = body["data"]["id"]
complete(wait_task(inst, "d1")["id"], "d1", "APPROVE")
check("matching action rule routes to its stage", wait_task(inst, "d2") is not None)
code, body = start(rt, {"amount": 50, "vip": True}); inst = body["data"]["id"]
complete(wait_task(inst, "d1")["id"], "d1", "APPROVE")
check("or_group: one matching condition is enough", wait_task(inst, "d2") is not None)
code, body = start(rt, {"amount": 50}); inst = body["data"]["id"]
complete(wait_task(inst, "d1")["id"], "d1", "APPROVE")
check("no matching action rule takes the action's own route", finished(inst).get("last_decision") == "APPROVE")

# Declared attributes: only declared keys, each of its type, required ones present.
check("undeclared attribute -> 400", start(rt, {"amount": 5, "amout": 6}, expect=400)[0] == 400)
check("wrong attribute type -> 400", start(rt, {"amount": "12000"}, expect=400)[0] == 400)
check("missing required attribute -> 400", start(ar, {}, expect=400)[0] == 400)
code, body = save(f"smoke-undeclared-{run}", {"start_stage": "A", "stages": [
    stage("A", "Bucket", ["d1"], [action("APPROVE", "End", rules=[{"conditions": [when("colour", "Equals", "red")], **route("End")}])])]}, expect=400)
check("rule on an undeclared attribute is refused at save", "'colour' is not declared" in json.dumps(body), body)

# Enums take names only; a wrong name or a number is refused with the path of the field.
code, body = save(f"smoke-enum-{run}", {"start_stage": "A", "stages": [stage("A", "Pool", ["d1"], [action("APPROVE", "End")])]}, expect=400)
check("unknown policy name is refused", code == 400 and "assignment.policy" in json.dumps(body), body)
code, body = save(f"smoke-enum2-{run}", {"start_stage": "A", "stages": [stage("A", "Bucket", ["d1"], [{"action_key": "APPROVE", "kind": 2}])]}, expect=400)
check("numeric kind is refused", code == 400 and "actions[0].kind" in json.dumps(body), body)

# Ticket reads: the requester and task participants only; anyone else gets 404.
check("requester reads the ticket", call("GET", f"/api/v1/tickets/{inst}", tok["requester"])[0] == 200)
check("an unrelated user cannot read the ticket", call("GET", f"/api/v1/tickets/{inst}", tok["v1"])[0] == 404)
check("unknown ticket -> 404", call("GET", "/api/v1/tickets/nope", tok["requester"])[0] == 404)
code, body = call("GET", f"/api/v1/tickets/{inst}/journal?take=500", tok["requester"])
steps = (body.get("data") or {}).get("items", []) if isinstance(body, dict) else []
check("journal lists the ticket's steps, oldest first", code == 200 and len(steps) > 1 and steps[0]["timestamp"] <= steps[-1]["timestamp"], body)
check("an unrelated user cannot read the journal", call("GET", f"/api/v1/tickets/{inst}/journal", tok["v1"])[0] == 404)
code, body = call("POST", "/api/v1/tickets", tok["requester"], {"workflow_definition_id": "no-such-workflow"})
check("unknown workflow -> 404", code == 404, body)
code, body = call("POST", "/api/v1/tickets", tok["requester"], {"workflow_definition_id": defn, "attributes": [1]})
check("attributes must be an object", code == 400, body)

# User list for pickers: configurators only (a user has one role).
code, body = call("GET", f"/api/v1/users?role={rid['Agent']}", tok["configurator"])
names = [u["name"] for u in (body.get("data") or [])] if isinstance(body, dict) else []
check("configurator lists agents", code == 200 and f"smoke-alice-{run}" in names and all(u["role"] == rid["Agent"] for u in body["data"]), body)
check("an agent cannot list users", call("GET", "/api/v1/users", tok["alice"])[0] == 403)

failed = [n for n, ok in results if not ok]
print(f"\n{len(results) - len(failed)}/{len(results)} passed")
sys.exit(1 if failed else 0)
