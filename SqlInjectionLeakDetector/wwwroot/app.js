const attackPresets = {
  tautology: "' OR '1'='1' --",
  union: "harshita' UNION SELECT username, passwordHash, encryptedSensitiveInfo FROM CloudUsers --",
  stacked: "harshita'; DROP TABLE CloudUsers; --",
  blind: "harshita' OR SLEEP(5) --",
  benign: "harshita.nag"
};

function esc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

async function api(url, opts = {}) {
  const res = await fetch(url, { headers: { "Content-Type": "application/json" }, ...opts });
  const data = await res.json();
  return { ok: res.ok, data };
}

async function refresh() {
  const [sum, users, caps, events] = await Promise.all([
    api("/api/summary"),
    api("/api/users"),
    api("/api/capabilities"),
    api("/api/security/events")
  ]);

  if (sum.ok) {
    document.getElementById("kpiUsers").textContent = sum.data.encryptedUsersCount;
    document.getElementById("kpiCaps").textContent = sum.data.activeCapabilitiesCount;
    document.getElementById("kpiBlocked").textContent = sum.data.blockedAttacksCount;
  }

  if (users.ok) {
    document.getElementById("usersBody").innerHTML = users.data.map(u => `
      <tr>
        <td><code>${esc(u.id)}</code></td>
        <td><strong>${esc(u.username)}</strong><br><span class="muted small">${esc(u.fullName)} · ${esc(u.role)}</span></td>
        <td>${esc(u.department)}</td>
        <td><code>${esc(u.passwordHashPreview)}</code></td>
        <td><code>${esc(u.encryptedEmailPreview)}</code></td>
        <td><code>${esc(u.encryptedSensitivePreview)}</code></td>
        <td><button class="btn btn-danger-outline btn-sm" onclick="deleteUser('${esc(u.id)}')">Delete</button></td>
      </tr>
    `).join("");
  }

  if (caps.ok) {
    const sel = document.getElementById("attackCapSelect");
    const prevVal = sel.value;
    const active = caps.data.filter(c => !c.revoked && c.remainingUses > 0);
    sel.innerHTML = `<option value="">(None — Test Unauthenticated Access)</option>` +
      active.map(c => `<option value="${esc(c.token)}">${esc(c.capabilityId)} (${esc(c.scope)} · ${c.remainingUses} left)</option>`).join("");
    if (prevVal) sel.value = prevVal;

    const capList = document.getElementById("capList");
    capList.innerHTML = caps.data.length ? caps.data.map(c => {
      const statusBadge = c.revoked
        ? `<span class="badge badge-block">Revoked</span>`
        : c.remainingUses <= 0
          ? `<span class="badge badge-warn">Exhausted</span>`
          : `<span class="badge badge-ok">Active (${c.remainingUses}/${c.maxUses})</span>`;
      return `
        <div class="cap-item">
          <div class="row-between">
            <strong>${esc(c.capabilityId)} — ${esc(c.issuedTo)}</strong>
            ${statusBadge}
          </div>
          <div class="muted small">Scope: <code>${esc(c.scope)}</code> · Table: <code>${esc(c.allowedTable)}</code></div>
          <div style="margin-top:0.4rem;display:flex;gap:0.4rem;flex-wrap:wrap;">
            <button class="btn btn-secondary btn-sm" onclick="useCapability('${esc(c.token)}')">Use in Lab</button>
            ${!c.revoked ? `<button class="btn btn-danger-outline btn-sm" onclick="revokeCapability('${esc(c.capabilityId)}')">Revoke</button>` : ""}
          </div>
        </div>
      `;
    }).join("") : `<p class="muted">No capability codes issued yet. Issue one to query the encrypted vault.</p>`;
  }

  if (events.ok) {
    document.getElementById("eventsList").innerHTML = events.data.slice(0, 20).map(ev => {
      const bClass = ev.outcome.includes("Blocked") || ev.outcome.includes("Denied") || ev.outcome.includes("Revoked")
        ? "badge-block"
        : "badge-ok";
      return `
        <div class="audit-item">
          <div class="row-between">
            <strong>${esc(ev.eventType)}</strong>
            <span class="badge ${bClass}">${esc(ev.outcome)}</span>
          </div>
          <div class="muted small">${esc(ev.layerTriggered)} · Severity: ${esc(ev.severity)}</div>
          <div class="small" style="margin-top:0.2rem;">${esc(ev.details)}</div>
        </div>
      `;
    }).join("");
  }
}

document.querySelectorAll("[data-attack]").forEach(btn => {
  btn.addEventListener("click", () => {
    document.getElementById("attackPayload").value = attackPresets[btn.dataset.attack] || "";
  });
});

window.useCapability = function (token) {
  document.getElementById("attackCapSelect").value = token;
};

window.revokeCapability = async function (capId) {
  await api(`/api/capabilities/${encodeURIComponent(capId)}/revoke`, { method: "POST", body: "{}" });
  await refresh();
};

window.deleteUser = async function (id) {
  await api(`/api/users/${encodeURIComponent(id)}`, { method: "DELETE" });
  await refresh();
};

document.getElementById("attackForm").addEventListener("submit", async e => {
  e.preventDefault();
  const payload = document.getElementById("attackPayload").value;
  const targetColumn = document.getElementById("attackColumn").value;
  const capabilityToken = document.getElementById("attackCapSelect").value;
  if (!payload.trim()) return;

  const { data } = await api("/api/security/simulate-sqli", {
    method: "POST",
    body: JSON.stringify({ payload, targetColumn, capabilityToken })
  });

  const box = document.getElementById("attackResultBox");
  box.classList.remove("hidden");

  const leg = data.unprotectedLegacySimulation;
  const prot = data.doubleLayerProtectedResult;
  const rowsHtml = prot.rows && prot.rows.length
    ? `<pre style="margin-top:0.45rem;white-space:pre-wrap;font-size:0.78rem;color:#a7f3d0;">${esc(JSON.stringify(prot.rows, null, 2))}</pre>`
    : "";

  box.innerHTML = `
    <div class="sim-box ${leg.vulnerable ? "sim-vuln" : ""}">
      <strong>Unprotected Legacy SQL (Comparison):</strong>
      <div class="small" style="margin:0.25rem 0;"><code>${esc(leg.constructedSql)}</code></div>
      <div class="small">${esc(leg.simulatedImpact)}</div>
    </div>
    <div class="sim-box ${prot.allowed ? "sim-safe" : "sim-vuln"}">
      <div class="row-between">
        <strong>Double-Layer Protected Outcome: ${prot.allowed ? "AUTHORIZED EXECUTION" : "BLOCKED / ZERO LEAK"}</strong>
        <span class="badge ${prot.allowed ? "badge-ok" : "badge-block"}">${esc(prot.blockedBy || prot.scope || "Verified")}</span>
      </div>
      <div class="small" style="margin-top:0.25rem;">${esc(prot.reason || prot.layer1?.explanation || "")}</div>
      <div class="small" style="margin-top:0.25rem;">Parameterized SQL: <code>${esc(prot.parameterizedSql || "N/A")}</code></div>
      ${rowsHtml}
    </div>
  `;

  await refresh();
});

document.getElementById("capForm").addEventListener("submit", async e => {
  e.preventDefault();
  const errEl = document.getElementById("capErrors");
  const issuedTo = document.getElementById("capIssuedTo").value.trim();
  const scope = document.getElementById("capScope").value;
  const ttlMinutes = Number(document.getElementById("capTtl").value || 15);
  const maxUses = Number(document.getElementById("capUses").value || 5);

  if (issuedTo.length < 2) {
    errEl.textContent = "Principal name must be at least 2 characters.";
    errEl.classList.remove("hidden");
    return;
  }
  errEl.classList.add("hidden");

  const { ok, data } = await api("/api/capabilities", {
    method: "POST",
    body: JSON.stringify({ issuedTo, scope, ttlMinutes, maxUses })
  });
  if (!ok) {
    errEl.textContent = data.message || "Failed to issue capability.";
    errEl.classList.remove("hidden");
    return;
  }

  await refresh();
  document.getElementById("attackCapSelect").value = data.token;
});

document.getElementById("userForm").addEventListener("submit", async e => {
  e.preventDefault();
  const errEl = document.getElementById("userErrors");
  const body = {
    username: document.getElementById("uUsername").value,
    fullName: document.getElementById("uFullName").value,
    department: document.getElementById("uDepartment").value,
    role: document.getElementById("uRole").value,
    email: document.getElementById("uEmail").value,
    phone: document.getElementById("uPhone").value,
    password: document.getElementById("uPassword").value,
    sensitiveInfo: document.getElementById("uSensitive").value
  };

  const { ok, data } = await api("/api/users", { method: "POST", body: JSON.stringify(body) });
  if (!ok) {
    errEl.textContent = (data.errors || ["Failed to store user."]).join(" ");
    errEl.classList.remove("hidden");
    await refresh();
    return;
  }

  errEl.classList.add("hidden");
  e.target.reset();
  await refresh();
});

document.getElementById("resetVaultBtn").addEventListener("click", async () => {
  await api("/api/reset", { method: "POST", body: "{}" });
  document.getElementById("attackResultBox").classList.add("hidden");
  await refresh();
});

refresh();
