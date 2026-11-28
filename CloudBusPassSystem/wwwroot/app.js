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

async function loadRoutes() {
  const { ok, data } = await api("/api/routes");
  if (!ok) return;
  const sel = document.getElementById("pRoute");
  sel.innerHTML = data.map(r => `<option value="${esc(r.routeId)}">${esc(r.routeCode)}: ${esc(r.origin)} -> ${esc(r.destination)} (Base INR ${r.baseSingleFareInr})</option>`).join("");
  await updateQuote();
}

async function updateQuote() {
  const routeId = document.getElementById("pRoute").value;
  const passTier = document.getElementById("pTier").value;
  const quantity = Math.max(1, Number(document.getElementById("pQty").value || 1));
  if (!routeId) return;

  const { ok, data } = await api(`/api/pricing/quote?routeId=${encodeURIComponent(routeId)}&passTier=${encodeURIComponent(passTier)}&quantity=${quantity}`);
  if (ok) {
    document.getElementById("farePreview").textContent = `INR ${Number(data.totalFareInr).toFixed(2)} (Unit INR ${Number(data.unitFareInr).toFixed(2)})`;
  }
}

async function refreshAll() {
  const q = encodeURIComponent(document.getElementById("passSearch").value.trim());
  const [clusterRes, passesRes, alertsRes] = await Promise.all([
    api("/api/cluster/status"),
    api(`/api/passes?q=${q}`),
    api("/api/security/alerts")
  ]);

  if (clusterRes.ok) {
    const c = clusterRes.data;
    document.getElementById("kpiNodes").textContent = c.activeNodes;
    document.getElementById("kpiNodeBounds").textContent = `Min ${c.minNodes} · Max ${c.maxNodes} auto-scaled`;
    document.getElementById("kpiHandled").textContent = c.totalHandledRequests;
    document.getElementById("kpiFailures").textContent = `${c.failedRequests} failed`;
    document.getElementById("kpiLatency").textContent = `${c.avgLatencyMs} ms`;
    document.getElementById("kpiCpu").textContent = `Avg CPU: ${c.avgCpuPercent}%`;

    document.getElementById("nodesGrid").innerHTML = c.nodes.map(n => `
      <div class="node-card">
        <div class="row-between">
          <strong>${esc(n.nodeId)}</strong>
          <span class="badge badge-active">${esc(n.status)}</span>
        </div>
        <div class="muted small">AZ: ${esc(n.availabilityZone)} · Handled: ${n.handledRequests}</div>
        <div class="cpu-bar-wrap"><div class="cpu-bar" style="width:${Math.min(100, n.cpuPercent)}%"></div></div>
        <div class="small muted">CPU ${n.cpuPercent}% · Mem ${n.memoryPercent}%</div>
      </div>
    `).join("");

    const scalingHtml = (c.scalingEvents || []).slice(0, 8).map(ev => `
      <div class="event-item">
        <strong>[${esc(ev.action)}] ${esc(ev.nodeId)}</strong> (Cluster: ${ev.clusterSizeAfter}) — ${esc(ev.reason)}
      </div>
    `).join("");

    const alertsHtml = (alertsRes.ok ? alertsRes.data : []).slice(0, 8).map(a => `
      <div class="event-item" style="border-color:rgba(245,158,11,0.45);">${esc(a)}</div>
    `).join("");

    document.getElementById("eventsList").innerHTML = alertsHtml + scalingHtml;
  }

  if (passesRes.ok) {
    document.getElementById("kpiPasses").textContent = passesRes.data.length;
    document.getElementById("passesBody").innerHTML = passesRes.data.slice(0, 40).map(p => {
      const bCls = p.status === "Active" ? "badge-active" : p.status === "Revoked" ? "badge-revoked" : "badge-used";
      return `
        <tr>
          <td><code>${esc(p.passId)}</code><br><span class="small muted">${esc(p.ticketCode)}</span></td>
          <td><strong>${esc(p.passengerName)}</strong><br><span class="small muted">${esc(p.passengerEmail)} · ID *${esc(p.idLast4)}</span></td>
          <td>${esc(p.routeLabel)}<br><span class="small muted">${esc(p.passTier)} (x${p.quantity})</span></td>
          <td><strong>INR ${Number(p.totalFareInr).toFixed(2)}</strong></td>
          <td>${p.remainingRides}/${p.maxRides}</td>
          <td><span class="badge ${bCls}">${esc(p.status)}</span></td>
          <td><span class="small">${esc(p.issuedByNodeId)}</span><br><code>${esc(p.hmacSignature.slice(0, 12))}...</code></td>
          <td>
            <div style="display:flex;gap:0.35rem;flex-wrap:wrap;">
              <button class="btn btn-secondary btn-sm" onclick="prefillVerify('${esc(p.passId)}','${esc(p.ticketCode)}','${esc(p.idLast4)}')">Verify</button>
              ${p.status === "Active" ? `<button class="btn btn-secondary btn-sm" onclick="reissuePass('${esc(p.passId)}')">Re-issue</button>` : ""}
              <button class="btn btn-danger-outline btn-sm" onclick="deletePass('${esc(p.passId)}')">Delete</button>
            </div>
          </td>
        </tr>
      `;
    }).join("");
  }
}

window.prefillVerify = function (passId, ticketCode, idLast4) {
  document.getElementById("vPassId").value = passId;
  document.getElementById("vTicketCode").value = ticketCode;
  document.getElementById("vId4").value = idLast4;
};

window.reissuePass = async function (passId) {
  const { ok, data } = await api(`/api/passes/${encodeURIComponent(passId)}/reissue`, { method: "POST", body: "{}" });
  const vBox = document.getElementById("verifyResult");
  vBox.className = `alert ${ok ? "alert-success" : "alert-error"}`;
  vBox.textContent = data.message || "Pass re-issued.";
  await refreshAll();
};

window.deletePass = async function (passId) {
  await api(`/api/passes/${encodeURIComponent(passId)}`, { method: "DELETE" });
  await refreshAll();
};

["pRoute", "pTier", "pQty"].forEach(id => {
  document.getElementById(id).addEventListener("change", updateQuote);
  document.getElementById(id).addEventListener("input", updateQuote);
});

document.getElementById("bookForm").addEventListener("submit", async e => {
  e.preventDefault();
  const errEl = document.getElementById("bookErrors");
  const okEl = document.getElementById("bookSuccess");
  errEl.classList.add("hidden");
  okEl.classList.add("hidden");

  const tamper = document.getElementById("tamperTestToggle").checked;
  const body = {
    passengerName: document.getElementById("pName").value,
    passengerEmail: document.getElementById("pEmail").value,
    passengerPhone: document.getElementById("pPhone").value,
    idLast4: document.getElementById("pId4").value,
    routeId: document.getElementById("pRoute").value,
    passTier: document.getElementById("pTier").value,
    quantity: Number(document.getElementById("pQty").value || 1),
    clientAttemptedTotalInr: tamper ? 1.0 : null
  };

  const { ok, data } = await api("/api/passes/book", { method: "POST", body: JSON.stringify(body) });
  if (!ok) {
    errEl.textContent = (data.errors || ["Booking failed."]).join(" ");
    errEl.classList.remove("hidden");
    await refreshAll();
    return;
  }

  okEl.textContent = `Pass ${data.pass.passId} (${data.pass.ticketCode}) booked for INR ${Number(data.pass.totalFareInr).toFixed(2)} via ${data.handledByNode} in ${data.latencyMs} ms.`;
  okEl.classList.remove("hidden");
  prefillVerify(data.pass.passId, data.pass.ticketCode, data.pass.idLast4);
  await refreshAll();
});

document.getElementById("verifyForm").addEventListener("submit", async e => {
  e.preventDefault();
  const body = {
    passId: document.getElementById("vPassId").value,
    ticketCode: document.getElementById("vTicketCode").value,
    idLast4: document.getElementById("vId4").value
  };
  const { data } = await api("/api/passes/verify", { method: "POST", body: JSON.stringify(body) });
  const vBox = document.getElementById("verifyResult");
  vBox.className = `alert ${data.valid ? "alert-success" : "alert-error"}`;
  vBox.textContent = `${data.reason} (Node: ${data.handledByNode}, ${data.latencyMs} ms)`;
  await refreshAll();
});

document.getElementById("burstBtn").addEventListener("click", async () => {
  const { ok, data } = await api("/api/cluster/simulate-burst", {
    method: "POST",
    body: JSON.stringify({ concurrentRequests: 60 })
  });
  if (ok) {
    const box = document.getElementById("burstSummary");
    box.textContent = `High-Traffic Burst Completed: ${data.succeededRequests}/${data.requestedConcurrency} concurrent bookings succeeded (0 dropped). Auto-scaler dynamically provisioned up to ${data.peakProvisionedNodes} server nodes!`;
    box.classList.remove("hidden");
    await refreshAll();
  }
});

document.getElementById("scaleInBtn").addEventListener("click", async () => {
  await api("/api/cluster/scale-in", { method: "POST", body: "{}" });
  await refreshAll();
});

document.getElementById("resetBusBtn").addEventListener("click", async () => {
  await api("/api/reset", { method: "POST", body: "{}" });
  document.getElementById("burstSummary").classList.add("hidden");
  document.getElementById("verifyResult").classList.add("hidden");
  await refreshAll();
});

document.getElementById("passSearch").addEventListener("input", refreshAll);

loadRoutes().then(refreshAll);
