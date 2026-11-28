const els = {
  ingestForm: document.getElementById("ingestForm"),
  formErrors: document.getElementById("formErrors"),
  classificationBanner: document.getElementById("classificationBanner"),
  recordsBody: document.getElementById("recordsBody"),
  auditList: document.getElementById("auditList"),
  searchInput: document.getElementById("searchInput"),
  categoryFilter: document.getElementById("categoryFilter"),
  legacyScanBtn: document.getElementById("legacyScanBtn"),
  resetDemoBtn: document.getElementById("resetDemoBtn"),
  editModal: document.getElementById("editModal"),
  editForm: document.getElementById("editForm"),
  editErrors: document.getElementById("editErrors"),
  closeModalBtn: document.getElementById("closeModalBtn"),
  cancelEditBtn: document.getElementById("cancelEditBtn"),
  closeModalBackdrop: document.getElementById("closeModalBackdrop")
};

let currentRecords = [];

const presets = {
  unique: {
    fullName: "Neha Deshmukh",
    email: "neha.deshmukh@cloudscale.io",
    phone: "+91 9823456789",
    department: "Serverless Compute",
    category: "Cluster Node",
    dataPayload: "AWS Lambda event-driven image pipeline concurrency reserve 150"
  },
  redundant: {
    fullName: "  harshita   nag ",
    email: "HARSHITA.NAG+alias@cloudops.io",
    phone: "9876543210",
    department: "Cloud Infrastructure",
    category: "IAM Account",
    dataPayload: "Primary AWS IAM Administrator provisioning key for ap-south-1 cluster"
  },
  falsePositive: {
    fullName: "Harshita Nag",
    email: "harshita.security@fintech.in",
    phone: "+91 9001122334",
    department: "Security Compliance",
    category: "Audit Policy",
    dataPayload: "SOC2 automated KMS key rotation verification policy for eu-central-1"
  }
};

function escapeHtml(str) {
  return String(str ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function badgeClass(classification) {
  if (classification === "Redundant") return "badge-redundant";
  if (classification === "False Positive") return "badge-fp";
  if (classification === "Unique & Verified") return "badge-unique";
  return "badge-removed";
}

function validateClient(payload) {
  const errs = [];
  if (!payload.fullName || payload.fullName.trim().length < 2) errs.push("Full Name must be at least 2 characters.");
  if (!payload.email || !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(payload.email.trim())) errs.push("Valid Email is required.");
  const digits = (payload.phone || "").replace(/\D/g, "");
  if (digits.length < 10 || digits.length > 15) errs.push("Phone must have 10 to 15 digits.");
  if (!payload.department || payload.department.trim().length < 2) errs.push("Department is required.");
  if (!payload.dataPayload || payload.dataPayload.trim().length < 5) errs.push("Data Payload must be at least 5 characters.");
  return errs;
}

async function fetchJson(url, options = {}) {
  const res = await fetch(url, {
    headers: { "Content-Type": "application/json" },
    ...options
  });
  const data = await res.json();
  return { ok: res.ok, status: res.status, data };
}

function renderMetrics(m) {
  document.getElementById("kpiDbCount").textContent = m.databaseRecordCount;
  document.getElementById("kpiBlocked").textContent = m.redundantBlockedCount;
  document.getElementById("kpiFalsePositives").textContent = m.falsePositivesRescuedCount;
  document.getElementById("kpiStorageSaved").textContent = `${m.storageSavedPercent}%`;
  document.getElementById("kpiAccuracy").textContent = `${m.accuracyScorePercent}%`;
  document.getElementById("kpiLatency").textContent = `Avg latency: ${m.avgValidationLatencyMs} ms`;
  document.getElementById("kpiSubmissions").textContent = `${m.totalSubmissions} total checks`;
}

function renderRecords(records) {
  currentRecords = records;
  if (!records.length) {
    els.recordsBody.innerHTML = `<tr><td colspan="8" class="muted">No matching records found in the cloud database.</td></tr>`;
    return;
  }

  els.recordsBody.innerHTML = records.map(r => `
    <tr>
      <td><code>${escapeHtml(r.id)}</code></td>
      <td><strong>${escapeHtml(r.fullName)}</strong><br><span class="muted small">${escapeHtml(r.department)}</span></td>
      <td>${escapeHtml(r.email)}<br><span class="muted small">${escapeHtml(r.phone)}</span></td>
      <td>${escapeHtml(r.category)}</td>
      <td>${escapeHtml(r.dataPayload)}</td>
      <td><span class="badge ${badgeClass(r.classification)}">${escapeHtml(r.classification)}</span></td>
      <td><code>${escapeHtml((r.fingerprint || "").slice(0, 12))}...</code></td>
      <td>
        <div class="action-cell">
          <button class="btn btn-secondary btn-sm" onclick="openEditModal('${escapeHtml(r.id)}')">Edit</button>
          <button class="btn btn-danger-outline btn-sm" onclick="deleteRecord('${escapeHtml(r.id)}')">Delete</button>
        </div>
      </td>
    </tr>
  `).join("");
}

function renderAuditLogs(logs) {
  if (!logs.length) {
    els.auditList.innerHTML = `<p class="muted">No audit events recorded yet.</p>`;
    return;
  }

  els.auditList.innerHTML = logs.slice(0, 25).map(log => `
    <div class="audit-item">
      <div class="audit-top">
        <div>
          <strong>${escapeHtml(log.inputName)}</strong>
          <span class="muted small">(${escapeHtml(log.inputEmail)})</span>
        </div>
        <span class="badge ${badgeClass(log.classification)}">${escapeHtml(log.classification)}</span>
      </div>
      <div class="small muted">${escapeHtml(log.actionTaken)} · Confidence: ${(Number(log.confidenceScore) * 100).toFixed(0)}%${log.matchedRecordId ? ` · Ref: ${escapeHtml(log.matchedRecordId)}` : ""}</div>
      <div class="small" style="margin-top:0.25rem;">${escapeHtml(log.reason)}</div>
    </div>
  `).join("");
}

function showClassificationResult(res) {
  els.classificationBanner.classList.remove("hidden", "result-unique", "result-redundant", "result-false-positive");
  if (res.classification === "Redundant") els.classificationBanner.classList.add("result-redundant");
  else if (res.classification === "False Positive") els.classificationBanner.classList.add("result-false-positive");
  else els.classificationBanner.classList.add("result-unique");

  const statusText = res.appendedToDatabase ? "Appended to Cloud Database" : "Blocked from Cloud Database";
  const matched = res.matchedRecordId ? `<div><strong>Matched Reference:</strong> <code>${escapeHtml(res.matchedRecordId)}</code> (${escapeHtml((res.matchedFields || []).join(", "))})</div>` : "";

  els.classificationBanner.innerHTML = `
    <div style="display:flex;justify-content:space-between;align-items:center;gap:0.5rem;flex-wrap:wrap;margin-bottom:0.35rem;">
      <strong>${escapeHtml(res.classification)} — ${statusText}</strong>
      <span class="badge ${badgeClass(res.classification)}">Confidence ${(Number(res.confidenceScore) * 100).toFixed(0)}%</span>
    </div>
    <div>${escapeHtml(res.reason)}</div>
    ${matched}
  `;
}

async function refreshAll() {
  const search = encodeURIComponent(els.searchInput.value.trim());
  const cat = encodeURIComponent(els.categoryFilter.value);
  const [metricsRes, recordsRes, auditRes] = await Promise.all([
    fetchJson("/api/metrics"),
    fetchJson(`/api/records?search=${search}&category=${cat}`),
    fetchJson("/api/audit")
  ]);

  if (metricsRes.ok) renderMetrics(metricsRes.data);
  if (recordsRes.ok) renderRecords(recordsRes.data);
  if (auditRes.ok) renderAuditLogs(auditRes.data);
}

document.querySelectorAll("[data-preset]").forEach(btn => {
  btn.addEventListener("click", () => {
    const p = presets[btn.dataset.preset];
    if (!p) return;
    document.getElementById("fullName").value = p.fullName;
    document.getElementById("email").value = p.email;
    document.getElementById("phone").value = p.phone;
    document.getElementById("department").value = p.department;
    document.getElementById("category").value = p.category;
    document.getElementById("dataPayload").value = p.dataPayload;
    els.formErrors.classList.add("hidden");
  });
});

els.ingestForm.addEventListener("submit", async e => {
  e.preventDefault();
  const payload = {
    fullName: document.getElementById("fullName").value,
    email: document.getElementById("email").value,
    phone: document.getElementById("phone").value,
    department: document.getElementById("department").value,
    category: document.getElementById("category").value,
    dataPayload: document.getElementById("dataPayload").value
  };

  const clientErrs = validateClient(payload);
  if (clientErrs.length) {
    els.formErrors.textContent = clientErrs.join(" ");
    els.formErrors.classList.remove("hidden");
    return;
  }
  els.formErrors.classList.add("hidden");

  const { ok, data } = await fetchJson("/api/records", {
    method: "POST",
    body: JSON.stringify(payload)
  });

  if (!ok) {
    els.formErrors.textContent = (data.validationErrors || [data.reason || "Submission failed"]).join(" ");
    els.formErrors.classList.remove("hidden");
    return;
  }

  showClassificationResult(data);
  await refreshAll();
});

els.legacyScanBtn.addEventListener("click", async () => {
  const { ok, data } = await fetchJson("/api/audit/legacy-scan", { method: "POST", body: "{}" });
  if (ok) {
    showClassificationResult({
      classification: "Unique & Verified",
      appendedToDatabase: true,
      confidenceScore: 1,
      reason: `Legacy Batch Audit completed: Scanned ${data.scannedCount} records -> Kept ${data.keptUniqueCount} Unique, Rescued ${data.falsePositivesPreservedCount} False Positive(s), Purged ${data.redundantRemovedCount} Redundant duplicate(s).`
    });
    await refreshAll();
  }
});

els.resetDemoBtn.addEventListener("click", async () => {
  await fetchJson("/api/reset", { method: "POST", body: "{}" });
  els.classificationBanner.classList.add("hidden");
  els.formErrors.classList.add("hidden");
  await refreshAll();
});

els.searchInput.addEventListener("input", refreshAll);
els.categoryFilter.addEventListener("change", refreshAll);

window.openEditModal = function (id) {
  const rec = currentRecords.find(r => r.id === id);
  if (!rec) return;
  document.getElementById("editId").value = rec.id;
  document.getElementById("editFullName").value = rec.fullName;
  document.getElementById("editEmail").value = rec.email;
  document.getElementById("editPhone").value = rec.phone;
  document.getElementById("editDepartment").value = rec.department;
  document.getElementById("editCategory").value = rec.category;
  document.getElementById("editDataPayload").value = rec.dataPayload;
  els.editErrors.classList.add("hidden");
  els.editModal.classList.remove("hidden");
};

function closeModal() {
  els.editModal.classList.add("hidden");
}

els.closeModalBtn.addEventListener("click", closeModal);
els.cancelEditBtn.addEventListener("click", closeModal);
els.closeModalBackdrop.addEventListener("click", closeModal);

els.editForm.addEventListener("submit", async e => {
  e.preventDefault();
  const id = document.getElementById("editId").value;
  const payload = {
    fullName: document.getElementById("editFullName").value,
    email: document.getElementById("editEmail").value,
    phone: document.getElementById("editPhone").value,
    department: document.getElementById("editDepartment").value,
    category: document.getElementById("editCategory").value,
    dataPayload: document.getElementById("editDataPayload").value
  };

  const clientErrs = validateClient(payload);
  if (clientErrs.length) {
    els.editErrors.textContent = clientErrs.join(" ");
    els.editErrors.classList.remove("hidden");
    return;
  }

  const { ok, data } = await fetchJson(`/api/records/${encodeURIComponent(id)}`, {
    method: "PUT",
    body: JSON.stringify(payload)
  });

  if (!ok) {
    els.editErrors.textContent = (data.validationErrors || [data.reason || "Update failed"]).join(" ");
    els.editErrors.classList.remove("hidden");
    return;
  }

  if (!data.appendedToDatabase) {
    els.editErrors.textContent = data.reason;
    els.editErrors.classList.remove("hidden");
    await refreshAll();
    return;
  }

  closeModal();
  showClassificationResult(data);
  await refreshAll();
});

window.deleteRecord = async function (id) {
  const { ok } = await fetchJson(`/api/records/${encodeURIComponent(id)}`, { method: "DELETE" });
  if (ok) await refreshAll();
};

refreshAll();
