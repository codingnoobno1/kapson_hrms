(() => {
  'use strict';

  const cfg = window.HR_PORTAL_CONFIG || {
    apiBaseUrl: 'http://localhost:7000',
    defaultTenant: 'kapson',
    portalName: 'Kapson HR Portal'
  };

  const API_BASE = cfg.apiBaseUrl.replace(/\/+$/, '');
  const SESSION_KEY = 'kapson_hr_portal_session_v1';

  const MASTER_TABS = [
    { key: 'Department', label: 'Department & Sub Dept', kind: 'master' },
    { key: 'Designation', label: 'Designations', kind: 'designation' },
    { key: 'Gender', label: 'Gender', kind: 'master' },
    { key: 'Qualification', label: 'Qualification', kind: 'master' },
    { key: 'Skill', label: 'Skills', kind: 'master' },
    { key: 'Location', label: 'Locations', kind: 'master' },
    { key: 'Grade', label: 'Grades', kind: 'master' },
    { key: 'LeaveType', label: 'Leave Types', kind: 'master' }
  ];

  const state = {
    session: loadSession(),
    activeView: 'dashboard',
    activeMasterTab: 'Department',
    mastersCache: [],
    designationsCache: [],
    employeesCache: [],
    modalMode: null,
    editingItem: null
  };

  const $ = (id) => document.getElementById(id);

  function loadSession() {
    try {
      const raw = sessionStorage.getItem(SESSION_KEY);
      return raw ? JSON.parse(raw) : null;
    } catch { return null; }
  }

  function saveSession(session) {
    state.session = session;
    if (session) sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
    else sessionStorage.removeItem(SESSION_KEY);
  }

  function esc(val) {
    return String(val ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  }

  let toastTimer = null;
  function showToast(msg, type = 'ok') {
    const el = $('toast');
    el.textContent = msg;
    el.className = `toast ${type}`;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.add('hidden'), 3400);
  }

  function showGlobalError(msg) {
    const el = $('globalAlert');
    if (!msg) { el.classList.add('hidden'); el.textContent = ''; return; }
    el.textContent = msg;
    el.classList.remove('hidden');
  }

  async function apiFetch(path, options = {}, allowRetry = true) {
    const headers = Object.assign({ 'Accept': 'application/json' }, options.headers || {});
    if (options.body && !headers['Content-Type']) headers['Content-Type'] = 'application/json';
    if (state.session?.accessToken && !options.anonymous) {
      headers['Authorization'] = `Bearer ${state.session.accessToken}`;
    }

    const res = await fetch(`${API_BASE}${path}`, { ...options, headers });

    if (res.status === 401 && allowRetry && state.session?.refreshToken && !options.anonymous) {
      const refreshed = await tryRefreshToken();
      if (refreshed) return apiFetch(path, options, false);
      saveSession(null);
      renderAuthState();
      throw new Error('Session expired. Please sign in again.');
    }

    if (res.status === 204) return null;

    const text = await res.text();
    let json = null;
    try { json = text ? JSON.parse(text) : null; } catch { /* plain text */ }

    if (!res.ok) {
      const detail = json?.title || json?.detail || json?.error || json?.message || text || `HTTP ${res.status}`;
      throw new Error(detail);
    }

    return json && Object.prototype.hasOwnProperty.call(json, 'data') ? json.data : json;
  }

  async function tryRefreshToken() {
    try {
      const res = await fetch(`${API_BASE}/api/mobile/v1/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
        body: JSON.stringify({ refreshToken: state.session.refreshToken, deviceId: 'hr-portal' })
      });
      if (!res.ok) return false;
      const grant = await res.json();
      saveSession(grant);
      return true;
    } catch { return false; }
  }

  async function checkBackendHealthOnLogin() {
    $('loginApiUrl').textContent = API_BASE;
    $('sidebarApiUrl').textContent = API_BASE;
    try {
      const [ready, migs] = await Promise.all([
        apiFetch('/health/ready', { anonymous: true }),
        apiFetch('/health/migrations', { anonymous: true })
      ]);
      const ok = ready?.status === 'Ready';
      $('loginHealthDot').className = `health-dot ${ok ? 'ok' : 'err'}`;
      const dbName = migs?.database || 'SQL';
      const applied = (migs?.hrManagement?.appliedCount || 0) + (migs?.identity?.appliedCount || 0);
      $('loginHealthText').textContent = ok
        ? `Backend Ready · DB: ${dbName} (${applied} migrations)`
        : 'Backend Degraded';
    } catch {
      $('loginHealthDot').className = 'health-dot err';
      $('loginHealthText').textContent = 'Backend unreachable — start ApiHost (:7000)';
    }
  }

  function renderAuthState() {
    const signedIn = !!state.session?.accessToken;
    $('loginView').classList.toggle('hidden', signedIn);
    $('appShell').classList.toggle('hidden', !signedIn);
    if (signedIn) {
      $('userDisplay').textContent = state.session.displayName || 'HR User';
      $('userTenant').textContent = state.session.tenantKey || cfg.defaultTenant;
      switchView(state.activeView);
    } else {
      checkBackendHealthOnLogin();
    }
  }

  async function handleLogin(ev) {
    ev.preventDefault();
    const errEl = $('loginError');
    errEl.classList.add('hidden');
    const btn = $('loginBtn');
    btn.disabled = true;
    btn.textContent = 'Signing in…';
    try {
      const grant = await apiFetch('/api/mobile/v1/auth/token', {
        method: 'POST',
        anonymous: true,
        body: JSON.stringify({
          userName: $('userName').value.trim(),
          password: $('password').value,
          deviceId: 'hr-portal'
        })
      });
      saveSession(grant);
      showToast(`Signed in as ${grant.displayName}`);
      renderAuthState();
    } catch (err) {
      errEl.textContent = err.message || 'Sign in failed.';
      errEl.classList.remove('hidden');
    } finally {
      btn.disabled = false;
      btn.textContent = 'Sign In to HR Portal';
    }
  }

  async function handleLogout() {
    try {
      if (state.session?.refreshToken) {
        await apiFetch('/api/mobile/v1/auth/revoke', {
          method: 'POST',
          anonymous: true,
          body: JSON.stringify({ refreshToken: state.session.refreshToken, allDevices: false })
        });
      }
    } catch { /* ignore */ }
    saveSession(null);
    renderAuthState();
    showToast('Signed out');
  }

  const VIEW_META = {
    dashboard: ['HR Dashboard', 'Live metrics from /api/mobile/v1/dashboard'],
    employees: ['Employees', 'Live employee directory from /api/hr/v1/employees/explorer'],
    leave: ['Leave & Attendance', 'Approvals & attendance reports via REST API'],
    masters: ['Masters & Designations', 'Full CRUD via /api/hr/v1/masters and /api/hr/v1/designations'],
    recruitment: ['Recruitment Pipeline', 'Openings pipeline & public careers API'],
    backend: ['Backend Health & Migrations', 'Standalone Vispl.HRManagement.ApiHost diagnostics']
  };

  function switchView(view) {
    state.activeView = view;
    showGlobalError(null);
    document.querySelectorAll('.nav-btn').forEach((b) => b.classList.toggle('active', b.dataset.view === view));
    document.querySelectorAll('.view').forEach((s) => s.classList.toggle('hidden', s.id !== `view-${view}`));
    const [title, sub] = VIEW_META[view] || ['HR Portal', ''];
    $('viewTitle').textContent = title;
    $('viewSubtitle').textContent = sub;
    loadActiveView();
  }

  async function loadActiveView() {
    showGlobalError(null);
    try {
      if (state.activeView === 'dashboard') await loadDashboard();
      else if (state.activeView === 'employees') await loadEmployees();
      else if (state.activeView === 'leave') await loadLeaveAndAttendance();
      else if (state.activeView === 'masters') await loadMastersView();
      else if (state.activeView === 'recruitment') await loadRecruitment();
      else if (state.activeView === 'backend') await loadBackendDiagnostics();
    } catch (err) {
      showGlobalError(err.message || 'Failed to load data from backend API.');
    }
  }

  // ---- 1. DASHBOARD ----
  async function loadDashboard() {
    const [dash, overview] = await Promise.all([
      apiFetch('/api/mobile/v1/dashboard'),
      apiFetch('/api/mobile/v1/dashboard/attendance-overview?pageSize=12').catch(() => null)
    ]);

    const kpis = dash?.headline?.kpis || [];
    $('kpiGrid').innerHTML = kpis.map((k) => `
      <div class="kpi-card">
        <div class="kpi-label">${esc(k.title)}</div>
        <div class="kpi-val">${esc(k.count)}${k.percentage != null ? ` <span style="font-size:.9rem;color:#64748b;font-weight:600;">(${k.percentage}%)</span>` : ''}</div>
        <div class="kpi-sub">${esc(k.denominatorLabel || k.caption || '')}</div>
      </div>
    `).join('') || '<div class="panel">No KPI metrics returned.</div>';

    const birthdays = dash?.peopleMoments?.birthdays || [];
    const anniversaries = dash?.peopleMoments?.anniversaries || [];
    const momentRows = [
      ...birthdays.slice(0, 6).map((b) => `<div style="padding:7px 0;border-bottom:1px solid #eef2f7;"><strong>${esc(b.displayName)}</strong> <span class="pill info">Birthday · ${esc(b.window)}</span><div style="font-size:.78rem;color:#64748b;">${esc(b.departmentCode || '—')} · ${esc(b.designation || '—')} · Turning ${esc(b.years)}</div></div>`),
      ...anniversaries.slice(0, 6).map((a) => `<div style="padding:7px 0;border-bottom:1px solid #eef2f7;"><strong>${esc(a.displayName)}</strong> <span class="pill ok">Anniversary · ${esc(a.years)} yrs</span><div style="font-size:.78rem;color:#64748b;">${esc(a.departmentCode || '—')} · ${esc(a.designation || '—')} · ${esc(a.date)}</div></div>`)
    ];
    $('momentsList').innerHTML = momentRows.length ? momentRows.join('') : '<span style="color:#64748b;font-size:.85rem;">No birthdays or anniversaries in this window.</span>';

    const events = dash?.upcomingEvents || [];
    $('eventsList').innerHTML = events.length
      ? events.slice(0, 8).map((e) => `<div style="padding:7px 0;border-bottom:1px solid #eef2f7;display:flex;justify-content:space-between;gap:8px;"><div><strong>${esc(e.name)}</strong><div style="font-size:.78rem;color:#64748b;">${esc(e.type || 'Event')} ${e.locationCode ? '· ' + esc(e.locationCode) : ''}</div></div><span class="pill">${esc(e.date)}</span></div>`).join('')
      : '<span style="color:#64748b;font-size:.85rem;">No upcoming events or holidays.</span>';

    const rows = overview?.rows?.items || [];
    $('attendanceOverviewBody').innerHTML = rows.length
      ? rows.map((r) => `
          <tr>
            <td><strong>${esc(r.displayName)}</strong></td>
            <td>${esc(r.departmentCode || '—')}</td>
            <td>${esc(r.designation || '—')}</td>
            <td>${esc(r.presentDays)}</td>
            <td>${esc(r.absentDays)}</td>
            <td>${esc(r.leaveDays)}</td>
            <td><span class="pill ${r.attendancePercent >= 85 ? 'ok' : r.attendancePercent >= 70 ? 'warn' : 'err'}">${esc(r.attendancePercent)}% · ${esc(r.statusBand)}</span></td>
          </tr>`).join('')
      : '<tr><td colspan="7" style="text-align:center;color:#64748b;">No attendance rows available.</td></tr>';
  }

  // ---- 2. EMPLOYEES ----
  async function loadEmployees() {
    if ($('empDeptFilter').options.length <= 1) {
      const depts = await apiFetch('/api/hr/v1/masters?category=Department&includeInactive=false').catch(() => []);
      const topDepts = (depts || []).filter((d) => !d.parentCode);
      $('empDeptFilter').innerHTML = '<option value="">All Departments</option>' +
        topDepts.map((d) => `<option value="${esc(d.code)}">${esc(d.name)}</option>`).join('');
    }
    const q = new URLSearchParams();
    const s = $('empSearch').value.trim();
    const dept = $('empDeptFilter').value;
    if (s) q.set('search', s);
    if (dept) q.set('departmentCode', dept);

    const rows = await apiFetch(`/api/hr/v1/employees/explorer?${q.toString()}`);
    state.employeesCache = rows || [];
    $('employeesBody').innerHTML = state.employeesCache.length
      ? state.employeesCache.map((e) => `
          <tr>
            <td><code>${esc(e.employeeNumber)}</code></td>
            <td><strong>${esc(e.displayName)}</strong></td>
            <td>${esc(e.departmentName || e.departmentCode || '—')}${e.subDepartmentName ? ` / ${esc(e.subDepartmentName)}` : ''}</td>
            <td>${esc(e.designation || '—')}</td>
            <td>${esc(e.locationName || '—')}</td>
            <td>${esc(e.gradeName || e.gradeCode || '—')}</td>
            <td>${esc(e.email || '—')}</td>
            <td>${esc(e.joinedOn || '—')}</td>
          </tr>`).join('')
      : '<tr><td colspan="8" style="text-align:center;color:#64748b;">No employees found.</td></tr>';
  }

  // ---- 3. LEAVE & ATTENDANCE ----
  async function loadLeaveAndAttendance() {
    const [queue, late, miss] = await Promise.all([
      apiFetch('/api/mobile/v1/leave/approvals').catch(() => ({ rows: [] })),
      apiFetch('/api/mobile/v1/attendance/reports/late-arrivals?pageSize=15').catch(() => ({ rows: { items: [] } })),
      apiFetch('/api/mobile/v1/attendance/reports/miss-punch?pageSize=15').catch(() => ({ rows: { items: [] } }))
    ]);

    const pending = queue?.rows || [];
    $('leaveApprovalsBody').innerHTML = pending.length
      ? pending.map((r) => `
          <tr>
            <td><strong>${esc(r.displayName)}</strong><div style="font-size:.75rem;color:#64748b;">${esc(r.departmentName || r.departmentCode || '')}</div></td>
            <td><span class="pill info">${esc(r.leaveTypeName || r.leaveTypeCode)}</span></td>
            <td>${esc(r.from)} → ${esc(r.to)}</td>
            <td>${esc(r.days)}</td>
            <td>${esc(r.reason || '—')}</td>
            <td><span class="pill warn">Waiting ${esc(r.waitingDays)}d</span></td>
            <td>
              ${r.isOwn ? '<span style="font-size:.78rem;color:#64748b;">Own request</span>' : `
                <button class="btn btn-success btn-sm" data-leave-action="Approve" data-id="${esc(r.requestId)}">Approve</button>
                <button class="btn btn-danger btn-sm" data-leave-action="Reject" data-id="${esc(r.requestId)}">Reject</button>
              `}
            </td>
          </tr>`).join('')
      : '<tr><td colspan="7" style="text-align:center;color:#64748b;">No pending leave approvals.</td></tr>';

    const lateRows = late?.rows?.items || [];
    $('lateArrivalsBody').innerHTML = lateRows.length
      ? lateRows.map((r) => `<tr><td><strong>${esc(r.displayName)}</strong></td><td>${esc(r.departmentCode || '—')}</td><td>${esc(r.arrivalTime)}</td><td><span class="pill warn">${esc(r.delayMinutes)} min</span></td></tr>`).join('')
      : '<tr><td colspan="4" style="text-align:center;color:#64748b;">No late arrivals recorded.</td></tr>';

    const missRows = miss?.rows?.items || [];
    $('missPunchBody').innerHTML = missRows.length
      ? missRows.map((r) => `<tr><td><strong>${esc(r.displayName)}</strong></td><td>${esc(r.departmentCode || '—')}</td><td>${esc(r.date)}</td><td><span class="pill err">${esc(r.missingSide)} · ${esc(r.state)}</span></td></tr>`).join('')
      : '<tr><td colspan="4" style="text-align:center;color:#64748b;">No open miss-punch exceptions.</td></tr>';
  }

  async function decideLeave(requestId, decision) {
    try {
      await apiFetch(`/api/mobile/v1/leave/requests/${encodeURIComponent(requestId)}/decision`, {
        method: 'POST',
        body: JSON.stringify({ decision, comment: `${decision}d via HR Portal` })
      });
      showToast(`Leave request ${decision.toLowerCase()}d.`);
      await loadLeaveAndAttendance();
    } catch (err) {
      showToast(err.message || 'Could not apply decision.', 'err');
    }
  }

  // ---- 4. MASTERS & DESIGNATIONS CRUD ----
  function renderMasterTabs() {
    $('masterTabs').innerHTML = MASTER_TABS.map((t) =>
      `<button type="button" class="tab-pill ${state.activeMasterTab === t.key ? 'active' : ''}" data-master-tab="${esc(t.key)}">${esc(t.label)}</button>`
    ).join('');
  }

  function parseMeta(json) {
    if (!json) return {};
    try { return JSON.parse(json) || {}; } catch { return {}; }
  }

  async function loadMastersView() {
    renderMasterTabs();
    const tab = MASTER_TABS.find((t) => t.key === state.activeMasterTab) || MASTER_TABS[0];
    $('mastersTitle').textContent = tab.label;

    if (tab.kind === 'designation') {
      const [desigs, masters] = await Promise.all([
        apiFetch('/api/hr/v1/designations'),
        apiFetch('/api/hr/v1/masters?includeInactive=true')
      ]);
      state.designationsCache = desigs || [];
      state.mastersCache = masters || [];
      renderDesignationsTable();
    } else {
      const [masters, emps] = await Promise.all([
        apiFetch('/api/hr/v1/masters?includeInactive=true'),
        tab.key === 'Department' && state.employeesCache.length === 0
          ? apiFetch('/api/hr/v1/employees/explorer').catch(() => [])
          : Promise.resolve(state.employeesCache)
      ]);
      state.mastersCache = masters || [];
      if (Array.isArray(emps)) state.employeesCache = emps;
      renderMastersTable(tab.key);
    }
  }

  function renderDesignationsTable() {
    const term = $('masterSearch').value.trim().toLowerCase();
    const rows = state.designationsCache.filter((d) =>
      !term || [d.name, d.code, d.gradeName, d.departmentName, d.description].some((v) => String(v || '').toLowerCase().includes(term))
    );
    $('mastersHead').innerHTML = '<tr><th>S.No.</th><th>Designation Name</th><th>Code</th><th>Grade</th><th>Department</th><th>Description</th><th>Status</th><th>Actions</th></tr>';
    $('mastersBody').innerHTML = rows.length
      ? rows.map((d, i) => `
          <tr>
            <td>${i + 1}</td>
            <td><strong>${esc(d.name)}</strong></td>
            <td><code>${esc(d.code)}</code></td>
            <td>${esc(d.gradeName || d.gradeCode || '—')}</td>
            <td>${esc(d.departmentName || d.departmentCode || '—')}</td>
            <td>${esc(d.description || '—')}</td>
            <td><span class="pill ${d.isActive ? 'ok' : ''}">${d.isActive ? 'ACTIVE' : 'INACTIVE'}</span></td>
            <td>
              <button class="btn btn-ghost btn-sm" data-edit-desig="${esc(d.id)}">Edit</button>
              <button class="btn btn-danger btn-sm" data-del-desig="${esc(d.id)}">Delete</button>
            </td>
          </tr>`).join('')
      : '<tr><td colspan="8" style="text-align:center;color:#64748b;">No designations found.</td></tr>';
  }

  function renderMastersTable(category) {
    const term = $('masterSearch').value.trim().toLowerCase();
    const rows = state.mastersCache
      .filter((m) => String(m.category).toLowerCase() === category.toLowerCase())
      .filter((m) => !term || [m.name, m.code, m.description, m.metadataJson].some((v) => String(v || '').toLowerCase().includes(term)));

    if (category === 'Department') {
      $('mastersHead').innerHTML = '<tr><th>S.No.</th><th>Department Name</th><th>Department Short Name</th><th>Sub Department Name</th><th>Sub Department Short Name</th><th>Department Head</th><th>HOD Code</th><th>Actions</th></tr>';
      $('mastersBody').innerHTML = rows.length
        ? rows.map((m, i) => {
            const meta = parseMeta(m.metadataJson);
            return `
              <tr>
                <td>${i + 1}</td>
                <td><strong>${esc(m.name)}</strong>${m.parentCode ? ` <span class="pill">Sub of ${esc(m.parentCode)}</span>` : ''}</td>
                <td><code>${esc(m.code)}</code></td>
                <td>${esc(meta.subDeptName || '—')}</td>
                <td>${esc(meta.subDeptShort || '—')}</td>
                <td>${esc(meta.deptHead || '—')}</td>
                <td>${esc(meta.hodCode || '—')}</td>
                <td>
                  <button class="btn btn-ghost btn-sm" data-edit-master="${m.id}">Edit</button>
                  <button class="btn btn-danger btn-sm" data-del-master="${m.id}">Delete</button>
                </td>
              </tr>`;
          }).join('')
        : '<tr><td colspan="8" style="text-align:center;color:#64748b;">No departments found.</td></tr>';
      return;
    }

    $('mastersHead').innerHTML = `<tr><th>S.No.</th><th>${esc(category)} Name</th><th>Code</th><th>Description</th><th>Status</th><th>Actions</th></tr>`;
    $('mastersBody').innerHTML = rows.length
      ? rows.map((m, i) => `
          <tr>
            <td>${i + 1}</td>
            <td><strong>${esc(m.name)}</strong></td>
            <td><code>${esc(m.code)}</code></td>
            <td>${esc(m.description || '—')}</td>
            <td><span class="pill ${m.isActive ? 'ok' : ''}">${m.isActive ? 'ACTIVE' : 'INACTIVE'}</span></td>
            <td>
              <button class="btn btn-ghost btn-sm" data-edit-master="${m.id}">Edit</button>
              <button class="btn btn-danger btn-sm" data-del-master="${m.id}">Delete</button>
            </td>
          </tr>`).join('')
      : '<tr><td colspan="6" style="text-align:center;color:#64748b;">No records found.</td></tr>';
  }

  function openMasterModal(existing = null) {
    const tab = MASTER_TABS.find((t) => t.key === state.activeMasterTab) || MASTER_TABS[0];
    state.modalMode = tab.kind;
    state.editingItem = existing;

    if (tab.kind === 'designation') {
      const grades = state.mastersCache.filter((m) => m.category === 'Grade' && m.isActive);
      const depts = state.mastersCache.filter((m) => m.category === 'Department' && m.isActive && !m.parentCode);
      $('modalTitle').textContent = existing ? 'Edit Designation' : 'Add Designation';
      $('modalBody').innerHTML = `
        <div class="modal-grid">
          <div class="field"><label>Designation Name *</label><input name="name" required value="${esc(existing?.name || '')}" placeholder="e.g., Software Engineer" /></div>
          <div class="field"><label>Code *</label><input name="code" required value="${esc(existing?.code || '')}" placeholder="e.g., SE" /></div>
          <div class="field"><label>Grade *</label>
            <select name="gradeCode" required>
              <option value="">Select Grade</option>
              ${grades.map((g) => `<option value="${esc(g.code)}" ${existing?.gradeCode === g.code ? 'selected' : ''}>${esc(g.name)}</option>`).join('')}
            </select>
          </div>
          <div class="field"><label>Department *</label>
            <select name="departmentCode" required>
              <option value="">Select Department</option>
              ${depts.map((d) => `<option value="${esc(d.code)}" ${existing?.departmentCode === d.code ? 'selected' : ''}>${esc(d.name)}</option>`).join('')}
            </select>
          </div>
        </div>
        <div class="field"><label>Description</label><textarea name="description" rows="2">${esc(existing?.description || '')}</textarea></div>
        <div class="field"><label>Status</label>
          <select name="isActive">
            <option value="true" ${existing?.isActive !== false ? 'selected' : ''}>Active</option>
            <option value="false" ${existing?.isActive === false ? 'selected' : ''}>Inactive</option>
          </select>
        </div>`;
    } else if (tab.key === 'Department') {
      const meta = parseMeta(existing?.metadataJson);
      $('modalTitle').textContent = existing ? 'Edit Department' : 'Add New Department';
      $('modalBody').innerHTML = `
        <div class="modal-grid">
          <div class="field"><label>Department Name *</label><input name="name" required value="${esc(existing?.name || '')}" placeholder="e.g., Information Technology" /></div>
          <div class="field"><label>Department Short Name *</label><input name="code" required ${existing ? 'readonly' : ''} value="${esc(existing?.code || '')}" placeholder="e.g., IT" /></div>
          <div class="field"><label>Sub Department Name *</label><input name="subDeptName" required value="${esc(meta.subDeptName || '')}" placeholder="e.g., Development" /></div>
          <div class="field"><label>Sub Department Short Name *</label><input name="subDeptShort" required value="${esc(meta.subDeptShort || '')}" placeholder="e.g., DEV" /></div>
          <div class="field"><label>Department Head</label>
            <select name="deptHead">
              <option value="">Select Department Head</option>
              ${state.employeesCache.map((e) => `<option value="${esc(e.employeeNumber)}" ${meta.deptHead === e.employeeNumber ? 'selected' : ''}>${esc(e.employeeNumber)} — ${esc(e.displayName)}</option>`).join('')}
            </select>
          </div>
          <div class="field"><label>HOD Code</label><input name="hodCode" value="${esc(meta.hodCode || '')}" placeholder="e.g., HOD01" /></div>
        </div>`;
    } else {
      $('modalTitle').textContent = `${existing ? 'Edit' : 'Add'} ${tab.label}`;
      $('modalBody').innerHTML = `
        <div class="modal-grid">
          <div class="field"><label>${esc(tab.key)} Name *</label><input name="name" required value="${esc(existing?.name || '')}" /></div>
          <div class="field"><label>Code *</label><input name="code" required ${existing ? 'readonly' : ''} value="${esc(existing?.code || '')}" /></div>
        </div>
        <div class="field"><label>Description</label><textarea name="description" rows="2">${esc(existing?.description || '')}</textarea></div>
        <div class="field"><label>Status</label>
          <select name="isActive">
            <option value="true" ${existing?.isActive !== false ? 'selected' : ''}>Active</option>
            <option value="false" ${existing?.isActive === false ? 'selected' : ''}>Inactive</option>
          </select>
        </div>`;
    }
    $('modalBackdrop').classList.remove('hidden');
  }

  function closeModal() {
    $('modalBackdrop').classList.add('hidden');
    state.editingItem = null;
  }

  async function saveModal(ev) {
    ev.preventDefault();
    const fd = new FormData($('modalForm'));
    const btn = $('modalSaveBtn');
    btn.disabled = true;
    try {
      if (state.modalMode === 'designation') {
        await apiFetch('/api/hr/v1/designations', {
          method: 'POST',
          body: JSON.stringify({
            id: state.editingItem?.id || null,
            name: String(fd.get('name') || '').trim(),
            code: String(fd.get('code') || '').trim().toUpperCase(),
            gradeCode: String(fd.get('gradeCode') || ''),
            departmentCode: String(fd.get('departmentCode') || ''),
            description: String(fd.get('description') || '').trim() || null,
            isActive: fd.get('isActive') !== 'false'
          })
        });
      } else {
        const category = state.activeMasterTab;
        let metadataJson = state.editingItem?.metadataJson || null;
        if (category === 'Department') {
          const meta = {};
          const subName = String(fd.get('subDeptName') || '').trim();
          const subShort = String(fd.get('subDeptShort') || '').trim().toUpperCase();
          const deptHead = String(fd.get('deptHead') || '').trim();
          const hodCode = String(fd.get('hodCode') || '').trim().toUpperCase();
          if (subName) meta.subDeptName = subName;
          if (subShort) meta.subDeptShort = subShort;
          if (deptHead) meta.deptHead = deptHead;
          if (hodCode) meta.hodCode = hodCode;
          metadataJson = JSON.stringify(meta);
        }
        await apiFetch('/api/hr/v1/masters', {
          method: 'POST',
          body: JSON.stringify({
            id: state.editingItem?.id || 0,
            tenantKey: state.session?.tenantKey || cfg.defaultTenant,
            category,
            name: String(fd.get('name') || '').trim(),
            code: String(fd.get('code') || '').trim().toUpperCase(),
            sortOrder: state.editingItem?.sortOrder || (state.mastersCache.length + 1),
            parentCode: state.editingItem?.parentCode || null,
            description: String(fd.get('description') || '').trim() || null,
            metadataJson,
            isActive: category === 'Department' ? true : fd.get('isActive') !== 'false'
          })
        });
      }
      closeModal();
      showToast('Saved successfully.');
      await loadMastersView();
    } catch (err) {
      showToast(err.message || 'Save failed.', 'err');
    } finally {
      btn.disabled = false;
    }
  }

  async function deleteItem(kind, id) {
    if (!confirm('Delete this record permanently?')) return;
    try {
      const path = kind === 'designation'
        ? `/api/hr/v1/designations/${encodeURIComponent(id)}`
        : `/api/hr/v1/masters/${encodeURIComponent(id)}`;
      await apiFetch(path, { method: 'DELETE' });
      showToast('Deleted successfully.');
      await loadMastersView();
    } catch (err) {
      showToast(err.message || 'Delete failed.', 'err');
    }
  }

  // ---- 5. RECRUITMENT ----
  async function loadRecruitment() {
    const tenant = state.session?.tenantKey || cfg.defaultTenant;
    const [pipeline, pub] = await Promise.all([
      apiFetch('/api/mobile/v1/recruitment/openings/pipeline'),
      apiFetch(`/api/public/v1/openings?tenant=${encodeURIComponent(tenant)}`, { anonymous: true }).catch(() => null)
    ]);

    const pubCount = Array.isArray(pub) ? pub.length : (pub?.openings?.length ?? pub?.items?.length ?? 'OK');
    $('publicCareersBadge').textContent = `Public Openings API: ${pubCount}`;

    const rows = pipeline?.openings || [];
    $('recruitmentBody').innerHTML = rows.length
      ? rows.map((r) => `
          <tr>
            <td><strong>${esc(r.title)}</strong> ${!r.isPublished ? '<span class="pill">DRAFT</span>' : ''}</td>
            <td>${esc(r.department || '—')}</td>
            <td>${esc(r.location || '—')}</td>
            <td><strong>${esc(r.totalApplicants)}</strong></td>
            <td><span class="pill info">${esc(r.newApplicants)}</span></td>
            <td>${esc(r.inProgress)}</td>
            <td><span class="pill ok">${esc(r.hired)}</span></td>
            <td>${esc(r.rejected)}</td>
          </tr>`).join('')
      : '<tr><td colspan="8" style="text-align:center;color:#64748b;">No open positions found.</td></tr>';
  }

  // ---- 6. BACKEND & MIGRATIONS DIAGNOSTICS ----
  async function loadBackendDiagnostics() {
    const [ready, migs, index] = await Promise.all([
      apiFetch('/health/ready', { anonymous: true }),
      apiFetch('/health/migrations', { anonymous: true }),
      apiFetch('/', { anonymous: true })
    ]);
    $('healthReadyJson').textContent = JSON.stringify(ready, null, 2);
    $('healthMigrationsJson').textContent = JSON.stringify(migs, null, 2);
    $('backendIndexJson').textContent = JSON.stringify(index, null, 2);
  }

  // ---- EVENTS ----
  $('loginForm').addEventListener('submit', handleLogin);
  $('fillDevBtn').addEventListener('click', () => {
    $('userName').value = 'hrdev';
    $('password').value = 'HrDev@2026!';
  });
  $('logoutBtn').addEventListener('click', handleLogout);
  $('refreshBtn').addEventListener('click', () => loadActiveView());
  $('empSearchBtn').addEventListener('click', () => loadEmployees());
  $('empDeptFilter').addEventListener('change', () => loadEmployees());
  $('empSearch').addEventListener('keydown', (e) => { if (e.key === 'Enter') loadEmployees(); });

  $('masterSearch').addEventListener('input', () => {
    if (state.activeMasterTab === 'Designation') renderDesignationsTable();
    else renderMastersTable(state.activeMasterTab);
  });
  $('addMasterBtn').addEventListener('click', () => openMasterModal(null));
  $('modalCloseBtn').addEventListener('click', closeModal);
  $('modalCancelBtn').addEventListener('click', closeModal);
  $('modalForm').addEventListener('submit', saveModal);

  document.querySelectorAll('.nav-btn').forEach((btn) => {
    btn.addEventListener('click', () => switchView(btn.dataset.view));
  });

  document.addEventListener('click', (e) => {
    const tabBtn = e.target.closest('[data-master-tab]');
    if (tabBtn) {
      state.activeMasterTab = tabBtn.dataset.masterTab;
      $('masterSearch').value = '';
      loadMastersView();
      return;
    }
    const editM = e.target.closest('[data-edit-master]');
    if (editM) {
      const item = state.mastersCache.find((x) => String(x.id) === editM.dataset.editMaster);
      if (item) openMasterModal(item);
      return;
    }
    const delM = e.target.closest('[data-del-master]');
    if (delM) { deleteItem('master', delM.dataset.delMaster); return; }

    const editD = e.target.closest('[data-edit-desig]');
    if (editD) {
      const item = state.designationsCache.find((x) => String(x.id) === editD.dataset.editDesig);
      if (item) openMasterModal(item);
      return;
    }
    const delD = e.target.closest('[data-del-desig]');
    if (delD) { deleteItem('designation', delD.dataset.delDesig); return; }

    const leaveBtn = e.target.closest('[data-leave-action]');
    if (leaveBtn) {
      decideLeave(leaveBtn.dataset.id, leaveBtn.dataset.leaveAction);
    }
  });

  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && !$('modalBackdrop').classList.contains('hidden')) closeModal();
  });

  renderAuthState();
})();
