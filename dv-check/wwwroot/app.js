const monthPicker = document.querySelector("#month-picker");
const loginView = document.querySelector("#login-view");
const dashboardView = document.querySelector("#dashboard-view");
const loginForm = document.querySelector("#login-form");
const transactionForm = document.querySelector("#transaction-form");
const transactionType = document.querySelector("#transaction-type");
const transactionCategory = document.querySelector("#transaction-category");
const transactionDate = document.querySelector("#transaction-date");
const transactionCancel = document.querySelector("#transaction-cancel");
const budgetForm = document.querySelector("#budget-form");
const notice = document.querySelector("#notice");
let antiforgeryToken = "";
let currency = "BDT";
let categories = [];
let editingTransactionId = null;
let noticeTimer;

class HttpError extends Error {
  constructor(message, status) {
    super(message);
    this.status = status;
  }
}

function currentMonth() {
  return new Date().toISOString().slice(0, 7);
}

function formatMoney(value) {
  return new Intl.NumberFormat(undefined, {
    style: "currency",
    currency,
    maximumFractionDigits: 2
  }).format(value);
}

function showNotice(message, isError = false) {
  window.clearTimeout(noticeTimer);
  notice.textContent = message;
  notice.classList.toggle("error", isError);
  notice.hidden = false;
  noticeTimer = window.setTimeout(() => { notice.hidden = true; }, 5000);
}

async function loadAntiforgeryToken() {
  const response = await fetch("/api/auth/csrf", { credentials: "same-origin" });
  if (!response.ok) {
    throw new HttpError("Could not start a secure session. Refresh and try again.", response.status);
  }
  const result = await response.json();
  antiforgeryToken = result.token;
}

async function request(path, options = {}) {
  const method = (options.method ?? "GET").toUpperCase();
  const headers = new Headers(options.headers);
  if (["POST", "PUT", "PATCH", "DELETE"].includes(method)) {
    if (!antiforgeryToken) await loadAntiforgeryToken();
    headers.set("X-CSRF-TOKEN", antiforgeryToken);
  }
  if (options.body !== undefined) headers.set("Content-Type", "application/json");

  const response = await fetch(path, {
    ...options,
    method,
    headers,
    credentials: "same-origin"
  });
  if (response.status === 204) return null;

  const contentType = response.headers.get("content-type") ?? "";
  const result = contentType.includes("json") ? await response.json() : null;
  if (!response.ok) {
    const message = result?.detail ?? result?.title ?? `Request failed (${response.status}).`;
    throw new HttpError(message, response.status);
  }
  return result;
}

function showLogin() {
  loginView.hidden = false;
  dashboardView.hidden = true;
  document.querySelector("#logout-button").hidden = true;
  document.querySelector("#account-name").textContent = "";
}

function showDashboard(username) {
  loginView.hidden = true;
  dashboardView.hidden = false;
  document.querySelector("#logout-button").hidden = false;
  document.querySelector("#account-name").textContent = username;
}

function setCategoryOptions() {
  const type = transactionType.value;
  const options = categories.filter(category => category.type === type);
  transactionCategory.replaceChildren();
  for (const category of options) {
    const option = document.createElement("option");
    option.value = category.name;
    option.textContent = category.name;
    transactionCategory.append(option);
  }
}

function setTransactionFormMode(transaction = null) {
  editingTransactionId = transaction?.id ?? null;
  document.querySelector("#transaction-form-eyebrow").textContent = transaction ? "EDIT RECORD" : "ADD A RECORD";
  document.querySelector("#transaction-form-title").textContent = transaction ? "Update transaction" : "New transaction";
  document.querySelector("#transaction-submit").textContent = transaction ? "Save changes" : "Add transaction";
  transactionCancel.hidden = !transaction;

  if (transaction) {
    transactionType.value = transaction.type;
    setCategoryOptions();
    transactionCategory.value = transaction.category;
    document.querySelector("#transaction-amount").value = transaction.amount;
    transactionDate.value = transaction.occurredAt.slice(0, 10);
    document.querySelector("#transaction-note").value = transaction.note ?? "";
  } else {
    transactionForm.reset();
    transactionType.value = "Expense";
    transactionDate.value = new Date().toISOString().slice(0, 10);
    setCategoryOptions();
  }
}

function renderTransactions(transactions) {
  const body = document.querySelector("#transaction-list");
  body.replaceChildren();
  document.querySelector("#transaction-count").textContent = String(transactions.length);

  if (transactions.length === 0) {
    const row = document.createElement("tr");
    const cell = document.createElement("td");
    cell.colSpan = 4;
    cell.className = "empty-row";
    cell.textContent = "No transactions for this month yet.";
    row.append(cell);
    body.append(row);
    return;
  }

  for (const transaction of transactions) {
    const row = document.createElement("tr");
    const dateCell = document.createElement("td");
    dateCell.className = "transaction-date";
    dateCell.textContent = new Intl.DateTimeFormat(undefined, {
      dateStyle: "medium",
      timeZone: "UTC"
    }).format(new Date(transaction.occurredAt));

    const detailCell = document.createElement("td");
    const detail = document.createElement("div");
    detail.className = "transaction-detail";
    const dot = document.createElement("span");
    dot.className = `transaction-dot ${transaction.type.toLowerCase()}`;
    dot.textContent = transaction.type === "Income" ? "↑" : "↓";
    const text = document.createElement("span");
    const category = document.createElement("strong");
    category.textContent = transaction.category;
    const note = document.createElement("small");
    note.textContent = transaction.note || transaction.type;
    text.append(category, note);
    detail.append(dot, text);
    detailCell.append(detail);

    const amountCell = document.createElement("td");
    amountCell.className = `amount ${transaction.type.toLowerCase()}`;
    amountCell.textContent = `${transaction.type === "Income" ? "+" : "−"}${formatMoney(transaction.amount)}`;

    const actionCell = document.createElement("td");
    const actions = document.createElement("div");
    actions.className = "row-actions";
    const edit = document.createElement("button");
    edit.className = "icon-button";
    edit.type = "button";
    edit.dataset.action = "edit";
    edit.dataset.id = transaction.id;
    edit.textContent = "Edit";
    edit.setAttribute("aria-label", `Edit ${transaction.category} transaction`);
    const remove = document.createElement("button");
    remove.className = "icon-button";
    remove.type = "button";
    remove.dataset.action = "delete";
    remove.dataset.id = transaction.id;
    remove.textContent = "Delete";
    remove.setAttribute("aria-label", `Delete ${transaction.category} transaction`);
    actions.append(edit, remove);
    actionCell.append(actions);

    row.append(dateCell, detailCell, amountCell, actionCell);
    body.append(row);
  }
}

function renderCategories(items) {
  const target = document.querySelector("#category-breakdown");
  target.replaceChildren();
  if (items.length === 0) {
    const empty = document.createElement("p");
    empty.className = "muted small";
    empty.textContent = "Your expenses will appear here.";
    target.append(empty);
    return;
  }

  const maximum = Math.max(...items.map(item => item.amount));
  for (const item of items) {
    const row = document.createElement("div");
    row.className = "category-item";
    const name = document.createElement("span");
    name.className = "category-name";
    name.textContent = item.category;
    const amount = document.createElement("span");
    amount.className = "category-amount";
    amount.textContent = formatMoney(item.amount);
    const bar = document.createElement("progress");
    bar.className = "category-progress";
    bar.max = 100;
    bar.value = Math.max(4, item.amount / maximum * 100);
    bar.setAttribute("aria-label", `${item.category} spending`);
    row.append(name, amount, bar);
    target.append(row);
  }
}

function renderSummary(summary) {
  currency = summary.currency;
  document.querySelector("#month-caption").textContent = new Intl.DateTimeFormat(undefined, {
    month: "long",
    year: "numeric",
    timeZone: "UTC"
  }).format(new Date(`${summary.month}-01T00:00:00Z`));
  document.querySelector("#income-total").textContent = formatMoney(summary.income);
  document.querySelector("#expense-total").textContent = formatMoney(summary.expenses);
  document.querySelector("#net-total").textContent = formatMoney(summary.net);

  const remaining = document.querySelector("#budget-remaining");
  const progress = document.querySelector("#budget-progress");
  const caption = document.querySelector("#budget-caption");
  if (summary.budget === null) {
    remaining.textContent = "Not set";
    progress.value = 0;
    progress.classList.remove("over-budget");
    caption.textContent = "Set a monthly budget below";
    document.querySelector("#budget-amount").value = "";
  } else {
    remaining.textContent = formatMoney(summary.budgetRemaining);
    const usedPercent = summary.budget > 0
      ? Math.min(100, Math.max(0, summary.expenses / summary.budget * 100))
      : 100;
    progress.value = usedPercent;
    progress.classList.toggle("over-budget", summary.expenses > summary.budget);
    caption.textContent = `${formatMoney(summary.expenses)} spent of ${formatMoney(summary.budget)}`;
    document.querySelector("#budget-amount").value = summary.budget;
  }
  renderCategories(summary.expensesByCategory);
}

async function refreshDashboard() {
  const month = monthPicker.value;
  const query = `?month=${encodeURIComponent(month)}`;
  const [summary, transactions] = await Promise.all([
    request(`/api/finance/summary${query}`),
    request(`/api/finance/transactions${query}`)
  ]);
  renderSummary(summary);
  renderTransactions(transactions);
}

async function loadDashboard(username) {
  showDashboard(username);
  try {
    categories = await request("/api/finance/categories");
    setCategoryOptions();
    setTransactionFormMode();
    await refreshDashboard();
  } catch (error) {
    if (error instanceof HttpError && error.status === 401) {
      showLogin();
      return;
    }
    showNotice(error.message, true);
  }
}

loginForm.addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(loginForm);
  try {
    const account = await request("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({
        username: form.get("username"),
        password: form.get("password")
      })
    });
    document.querySelector("#password").value = "";
    await loadAntiforgeryToken();
    await loadDashboard(account.username);
  } catch (error) {
    showNotice(error.message, true);
  }
});

transactionType.addEventListener("change", setCategoryOptions);
transactionForm.addEventListener("submit", async event => {
  event.preventDefault();
  const form = new FormData(transactionForm);
  const payload = {
    type: form.get("type"),
    amount: Number(form.get("amount")),
    category: form.get("category"),
    note: form.get("note") || null,
    occurredAt: `${form.get("date")}T00:00:00Z`
  };
  const isEditing = editingTransactionId !== null;
  const path = isEditing
    ? `/api/finance/transactions/${editingTransactionId}`
    : "/api/finance/transactions";
  try {
    await request(path, {
      method: isEditing ? "PUT" : "POST",
      body: JSON.stringify(payload)
    });
    setTransactionFormMode();
    await refreshDashboard();
    showNotice(isEditing ? "Transaction updated." : "Transaction added.");
  } catch (error) {
    showNotice(error.message, true);
  }
});

transactionCancel.addEventListener("click", () => setTransactionFormMode());
document.querySelector("#transaction-list").addEventListener("click", async event => {
  const button = event.target.closest("button[data-action]");
  if (!button) return;
  const id = button.dataset.id;
  try {
    if (button.dataset.action === "edit") {
      const transaction = await request(`/api/finance/transactions/${id}`);
      setTransactionFormMode(transaction);
      document.querySelector("#transaction-form").scrollIntoView({ behavior: "smooth", block: "start" });
      return;
    }
    if (button.dataset.action === "delete" && window.confirm("Delete this transaction?")) {
      await request(`/api/finance/transactions/${id}`, { method: "DELETE" });
      await refreshDashboard();
      showNotice("Transaction deleted.");
    }
  } catch (error) {
    showNotice(error.message, true);
  }
});

budgetForm.addEventListener("submit", async event => {
  event.preventDefault();
  const amount = Number(new FormData(budgetForm).get("amount"));
  try {
    await request(`/api/finance/budgets/${encodeURIComponent(monthPicker.value)}`, {
      method: "PUT",
      body: JSON.stringify({ amount })
    });
    await refreshDashboard();
    showNotice("Monthly budget saved.");
  } catch (error) {
    showNotice(error.message, true);
  }
});

monthPicker.addEventListener("change", async () => {
  try {
    await refreshDashboard();
  } catch (error) {
    showNotice(error.message, true);
  }
});

document.querySelector("#logout-button").addEventListener("click", async () => {
  try {
    await request("/api/auth/logout", { method: "POST" });
    showLogin();
  } catch (error) {
    showNotice(error.message, true);
  }
});

async function initialize() {
  monthPicker.value = currentMonth();
  transactionDate.value = new Date().toISOString().slice(0, 10);
  try {
    await loadAntiforgeryToken();
    const account = await request("/api/auth/me");
    await loadDashboard(account.username);
  } catch (error) {
    if (error instanceof HttpError && error.status === 401) {
      showLogin();
      return;
    }
    showLogin();
    showNotice(error.message, true);
  }
}

initialize();
