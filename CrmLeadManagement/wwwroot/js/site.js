// Lightweight modal + UI helpers (no backend calls — UI only)

// Global fetch helper: sends same-origin credentials and redirects to /login on 401 Unauthorized
(function () {
  const originalFetch = window.fetch;
  window.fetch = async function (resource, init) {
    init = init || {};
    if (!init.credentials) {
      init.credentials = 'same-origin';
    }
    const response = await originalFetch(resource, init);
    if (response.status === 401) {
      const url = typeof resource === 'string' ? resource : (resource?.url || '');
      if (url.includes('/api/')) {
        window.location.href = '/login?returnUrl=' + encodeURIComponent(window.location.pathname + window.location.search);
      }
    }
    return response;
  };
})();

// Safe global HTML escaping helper
window.escapeHtml = function (str) {
  if (str === null || str === undefined) return '';
  return String(str)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
};

function openModal(id) {
  const el = document.getElementById(id);
  if (el) {
    el.classList.add('show');
    el.classList.add('open');
    el.style.display = 'flex';
  }
}

function closeModal(id) {
  const el = document.getElementById(id);
  if (el) {
    el.classList.remove('show');
    el.classList.remove('open');
    el.style.display = 'none';
  }
}

// Close modal when clicking the backdrop itself
document.addEventListener('click', function (e) {
  if (e.target.classList && e.target.classList.contains('modal-backdrop-custom')) {
    e.target.classList.remove('show');
    e.target.classList.remove('open');
    e.target.style.display = 'none';
  }
});

// Close modal with Escape key
document.addEventListener('keydown', function (e) {
  if (e.key === 'Escape') {
    document.querySelectorAll('.modal-backdrop-custom').forEach(m => {
      m.classList.remove('show');
      m.classList.remove('open');
      m.style.display = 'none';
    });
  }
});

// Toggle inline "add" forms within modals (e.g., Add Call, Add Follow-up)
function toggleAddForm(id) {
  const el = document.getElementById(id);
  if (!el) return;
  el.style.display = (el.style.display === 'none' || !el.style.display) ? 'block' : 'none';
}

// Simple client-side table filter used on Assigned List page
function filterAssignedTable() {
  const search = (document.getElementById('searchInput')?.value || '').toLowerCase();
  const status = document.getElementById('statusFilter')?.value || '';
  const employee = document.getElementById('employeeFilter')?.value || '';
  const date = document.getElementById('dateFilter')?.value || '';
  let visible = 0;

  document.querySelectorAll('#assignedTable tbody tr').forEach(row => {
    const text = row.innerText.toLowerCase();
    const rowStatus = row.getAttribute('data-status') || '';
    const rowEmployee = row.getAttribute('data-employee') || '';
    const rowDate = row.getAttribute('data-date') || '';

    const matchesSearch = !search || text.includes(search);
    const matchesStatus = !status || rowStatus === status;
    const matchesEmployee = !employee || rowEmployee === employee;
    const matchesDate = !date || rowDate.includes(date) || date.includes(rowDate);

    const isMatch = matchesSearch && matchesStatus && matchesEmployee && matchesDate;
    row.style.display = isMatch ? '' : 'none';
    if (isMatch) visible++;
  });
}

// Simple client-side table filter used on Lead List page
function filterLeadListTable() {
  const search = (document.getElementById('leadListSearch')?.value || '').toLowerCase();
  const status = document.getElementById('leadStatusFilter')?.value || '';
  let visible = 0;

  document.querySelectorAll('#leadTable tbody tr').forEach(row => {
    const text = row.innerText.toLowerCase();
    const rowStatus = row.getAttribute('data-status') || '';

    const matchesSearch = !search || text.includes(search);
    const matchesStatus = !status || rowStatus === status;

    const isMatch = matchesSearch && matchesStatus;
    row.style.display = isMatch ? '' : 'none';
    if (isMatch) visible++;
  });

  const hint = document.getElementById('leadCountHint');
  if (hint) hint.textContent = `${visible} leads found`;
  const pageInfo = document.getElementById('leadPaginationInfo');
  if (pageInfo) pageInfo.textContent = `Showing ${visible > 0 ? '1–' + visible : '0'} of ${visible} leads`;
}

function clearLeadListFilters() {
  const s = document.getElementById('leadListSearch');
  const st = document.getElementById('leadStatusFilter');
  if (s) s.value = '';
  if (st) st.value = '';
  filterLeadListTable();
}

// Sidebar toggle for small screens
function toggleSidebar() {
  document.querySelector('.sidebar')?.classList.toggle('show-mobile');
}

// ===== Add / Edit Lead modal (shared by Lead List and Assigned List) =====

function setLeadFormField(fieldName, value) {
  const el = document.querySelector(`#leadForm [name="${fieldName}"]`);
  if (el) el.value = value ?? '';
}

let purchaseItemsRequest = 0;

function setPurchaseVisibility(purchaseType) {
  const isSelected = Boolean(purchaseType);
  const fields = {
    purchaseCategoryField: isSelected,
    purchaseDetailsFields: isSelected,
    purchaseFeaturesField: isSelected,
    purchasePriceField: isSelected,
    purchaseTaxField: isSelected,
    purchaseTotalPriceField: isSelected,
    purchaseQuantityField: purchaseType === 'Product',
    purchaseProductAdditionalRequirementsField: purchaseType === 'Product',
    purchaseDurationField: purchaseType === 'Service',
    purchaseStartDateField: purchaseType === 'Service',
    purchaseEndDateField: purchaseType === 'Service',
    purchaseAdditionalRequirementsField: purchaseType === 'Service',
    purchaseProjectTypeField: purchaseType === 'CustomSoftware',
    purchasePlatformField: purchaseType === 'CustomSoftware',
    purchaseTechnologyStackField: purchaseType === 'CustomSoftware',
    purchaseExpectedDeliveryDateField: purchaseType === 'CustomSoftware',
    customRequirementsField: purchaseType === 'CustomSoftware'
  };
  Object.entries(fields).forEach(([id, visible]) => {
    const field = document.getElementById(id);
    if (field) field.hidden = !visible;
  });

  const itemLabel = document.getElementById('purchaseItemLabel');
  const categoryLabel = document.getElementById('purchaseCategoryLabel');
  if (itemLabel) itemLabel.textContent = purchaseType === 'Product'
    ? 'Product Name'
    : purchaseType === 'Service' ? 'Service Name' : purchaseType === 'CustomSoftware' ? 'Software Name' : 'Product / Service / Software Name';
  if (categoryLabel) categoryLabel.textContent = purchaseType === 'Product'
    ? 'Product Category'
    : purchaseType === 'Service' ? 'Service Category' : purchaseType === 'CustomSoftware' ? 'Software Category' : 'Category';
}

function setPurchaseError(message) {
  const error = document.getElementById('purchaseItemError');
  if (error) error.textContent = message;
}

function clearPurchaseValues() {
  setLeadFormField('Input.PurchaseItemId', '');
  setLeadFormField('Input.PurchaseCategory', '');
  setLeadFormField('Input.PurchaseDescription', '');
  setLeadFormField('Input.PurchaseFeatures', '');
  setLeadFormField('Input.PurchasePrice', '');
  setLeadFormField('Input.PurchaseTaxRate', '');
  setLeadFormField('Input.PurchaseTaxName', '');
  setLeadFormField('Input.PurchaseTax', '');
  setLeadFormField('Input.PurchaseTotalPrice', '');
  setLeadFormField('Input.PurchaseProjectType', '');
  setLeadFormField('Input.PurchasePlatform', '');
  setLeadFormField('Input.PurchaseTechnologyStack', '');
  setLeadFormField('Input.PurchaseQuantity', '');
  setLeadFormField('Input.PurchaseProductDate', '');
  setLeadFormField('Input.PurchaseProductAdditionalRequirements', '');
  setLeadFormField('Input.PurchaseDuration', '');
  setLeadFormField('Input.PurchaseStartDate', '');
  setLeadFormField('Input.PurchaseEndDate', '');
  setLeadFormField('Input.PurchaseExpectedDeliveryDate', '');
  setLeadFormField('Input.PurchaseAdditionalRequirements', '');
  setLeadFormField('Input.CustomRequirements', '');
}

function addPurchaseOption(select, value, label, details = {}) {
  const option = document.createElement('option');
  option.value = value ?? '';
  option.textContent = label ?? '';
  option.dataset.description = details.description ?? '';
  option.dataset.features = details.features ?? '';
  option.dataset.category = details.category ?? '';
  option.dataset.projectType = details.projectType ?? '';
  option.dataset.platform = details.platform ?? '';
  option.dataset.technologyStack = details.technologyStack ?? '';
  option.dataset.price = details.price ?? '';
  option.dataset.taxRate = details.taxRate ?? '';
  option.dataset.taxName = details.taxName ?? '';
  option.dataset.duration = details.duration ?? '';
  select.appendChild(option);
  return option;
}

function purchaseValue(savedPurchase, key, selectedItem, dataKey) {
  return savedPurchase && Object.prototype.hasOwnProperty.call(savedPurchase, key)
    ? savedPurchase[key] ?? ''
    : selectedItem.dataset[dataKey] ?? '';
}

function calculatePurchaseTotal() {
  const price = Number(document.getElementById('leadPurchasePrice')?.value);
  const rate = Number(document.getElementById('leadPurchaseTaxRate')?.value) || 0;
  const taxField = document.getElementById('leadPurchaseTax');
  const totalField = document.getElementById('leadPurchaseTotalPrice');
  if (!Number.isFinite(price) || !document.getElementById('leadPurchasePrice')?.value) {
    if (taxField) taxField.value = '';
    if (totalField) totalField.value = '';
    return;
  }
  const tax = Math.round((price * rate / 100 + Number.EPSILON) * 100) / 100;
  if (taxField) taxField.value = tax.toFixed(2);
  if (totalField) totalField.value = (price + tax).toFixed(2);
}

function restorePurchaseManualFields(savedPurchase) {
  if (!savedPurchase) return;
  setLeadFormField('Input.PurchaseQuantity', savedPurchase.purchaseQuantity);
  setLeadFormField('Input.PurchaseProductDate', savedPurchase.purchaseProductDate);
  setLeadFormField('Input.PurchaseProductAdditionalRequirements', savedPurchase.purchaseProductAdditionalRequirements);
  setLeadFormField('Input.PurchaseDuration', savedPurchase.purchaseDuration);
  setLeadFormField('Input.PurchaseStartDate', savedPurchase.purchaseStartDate);
  setLeadFormField('Input.PurchaseEndDate', savedPurchase.purchaseEndDate);
  setLeadFormField('Input.PurchaseExpectedDeliveryDate', savedPurchase.purchaseExpectedDeliveryDate);
  setLeadFormField('Input.PurchaseAdditionalRequirements', savedPurchase.purchaseAdditionalRequirements);
  setLeadFormField('Input.CustomRequirements', savedPurchase.customRequirements);
}

function populatePurchaseDetails(savedPurchase = null) {
  const form = document.getElementById('leadForm');
  const itemSelect = form?.querySelector('[name="Input.PurchaseItemId"]');
  const selectedItem = itemSelect?.selectedOptions[0];
  if (!selectedItem || !selectedItem.value) return;

  setLeadFormField('Input.PurchaseCategory', purchaseValue(savedPurchase, 'purchaseCategory', selectedItem, 'category'));
  setLeadFormField('Input.PurchaseDescription', purchaseValue(savedPurchase, 'purchaseDescription', selectedItem, 'description'));
  setLeadFormField('Input.PurchaseFeatures', purchaseValue(savedPurchase, 'purchaseFeatures', selectedItem, 'features'));
  setLeadFormField('Input.PurchaseProjectType', purchaseValue(savedPurchase, 'purchaseProjectType', selectedItem, 'projectType'));
  setLeadFormField('Input.PurchasePlatform', purchaseValue(savedPurchase, 'purchasePlatform', selectedItem, 'platform'));
  setLeadFormField('Input.PurchaseTechnologyStack', purchaseValue(savedPurchase, 'purchaseTechnologyStack', selectedItem, 'technologyStack'));
  setLeadFormField('Input.PurchasePrice', purchaseValue(savedPurchase, 'purchasePrice', selectedItem, 'price'));
  setLeadFormField('Input.PurchaseTaxRate', purchaseValue(savedPurchase, 'purchaseTaxRate', selectedItem, 'taxRate'));
  setLeadFormField('Input.PurchaseTaxName', purchaseValue(savedPurchase, 'purchaseTaxName', selectedItem, 'taxName'));
  const taxName = document.getElementById('purchaseTaxName');
  if (taxName) taxName.textContent = document.getElementById('leadPurchaseTaxName')?.value || '';
  const purchaseType = form.querySelector('[name="Input.PurchaseType"]')?.value;
  const durationSelect = form.querySelector('[name="Input.PurchaseDuration"]');
  if (durationSelect && !savedPurchase && purchaseType === 'Service' && !durationSelect.value && selectedItem.dataset.duration) {
    if (![...durationSelect.options].some(option => option.value === selectedItem.dataset.duration)) {
      addPurchaseOption(durationSelect, selectedItem.dataset.duration, selectedItem.dataset.duration);
    }
    durationSelect.value = selectedItem.dataset.duration;
  }
  if (savedPurchase && Object.prototype.hasOwnProperty.call(savedPurchase, 'purchaseTax')) {
    setLeadFormField('Input.PurchaseTax', savedPurchase.purchaseTax);
    setLeadFormField('Input.PurchaseTotalPrice', savedPurchase.purchaseTotalPrice);
  } else {
    calculatePurchaseTotal();
  }
}

async function loadPurchaseItems(purchaseType, savedPurchase = null) {
  const form = document.getElementById('leadForm');
  const itemSelect = form?.querySelector('[name="Input.PurchaseItemId"]');
  const durationSelect = form?.querySelector('[name="Input.PurchaseDuration"]');
  if (!form || !itemSelect || !durationSelect) return;

  const requestId = ++purchaseItemsRequest;
  setPurchaseVisibility(purchaseType);
  clearPurchaseValues();
  itemSelect.replaceChildren();
  addPurchaseOption(itemSelect, '', 'Select an item');
  durationSelect.replaceChildren();
  addPurchaseOption(durationSelect, '', 'Select duration');
  setPurchaseError('');

  if (!purchaseType) return;

  try {
    const url = new URL(form.dataset.purchaseItemsUrl, window.location.origin);
    url.searchParams.set('purchaseType', purchaseType);
    const response = await fetch(url, { headers: { Accept: 'application/json' } });
    if (!response.ok) throw new Error(`Catalog request failed (${response.status}).`);

    const data = await response.json();
    if (requestId !== purchaseItemsRequest) return;

    const items = Array.isArray(data.items) ? data.items : [];
    items.forEach(item => addPurchaseOption(itemSelect, item.id, item.name, {
      description: item.description,
      features: item.features,
      category: item.category,
      projectType: item.projectType,
      platform: item.platforms,
      technologyStack: item.technologies,
      price: item.price,
      taxRate: item.taxRate,
      taxName: item.taxName,
      duration: item.deliveryTime
    }));

    const durations = Array.isArray(data.durations) ? data.durations : [];
    durations.forEach(duration => addPurchaseOption(durationSelect, duration, duration));

    if (savedPurchase?.purchaseItemId != null) {
      const savedId = String(savedPurchase.purchaseItemId);
      if (![...itemSelect.options].some(option => option.value === savedId)) {
        addPurchaseOption(itemSelect, savedId, savedPurchase.purchaseItemName || 'Previously selected item', {
          description: savedPurchase.purchaseDescription,
          features: savedPurchase.purchaseFeatures,
          category: savedPurchase.purchaseCategory,
          projectType: savedPurchase.purchaseProjectType,
          platform: savedPurchase.purchasePlatform,
          technologyStack: savedPurchase.purchaseTechnologyStack,
          price: savedPurchase.purchasePrice,
          taxRate: savedPurchase.purchaseTaxRate,
          taxName: savedPurchase.purchaseTaxName
        });
      }
      itemSelect.value = savedId;
    }

    if (savedPurchase?.purchaseDuration) {
      const savedDuration = String(savedPurchase.purchaseDuration);
      if (![...durationSelect.options].some(option => option.value === savedDuration)) {
        addPurchaseOption(durationSelect, savedDuration, savedDuration);
      }
      durationSelect.value = savedDuration;
    }
    populatePurchaseDetails(savedPurchase);
    restorePurchaseManualFields(savedPurchase);
  } catch (error) {
    if (requestId !== purchaseItemsRequest) return;
    console.error('Unable to load purchase catalog items.', error);
    setPurchaseError('Unable to load catalog items. Please try again.');
    if (savedPurchase?.purchaseItemId != null) {
      const savedId = String(savedPurchase.purchaseItemId);
      addPurchaseOption(itemSelect, savedId, savedPurchase.purchaseItemName || 'Previously selected item', {
        description: savedPurchase.purchaseDescription,
        features: savedPurchase.purchaseFeatures,
        category: savedPurchase.purchaseCategory,
        projectType: savedPurchase.purchaseProjectType,
        platform: savedPurchase.purchasePlatform,
        technologyStack: savedPurchase.purchaseTechnologyStack,
        price: savedPurchase.purchasePrice,
        taxRate: savedPurchase.purchaseTaxRate,
        taxName: savedPurchase.purchaseTaxName
      });
      itemSelect.value = savedId;
      if (savedPurchase.purchaseDuration) {
        addPurchaseOption(durationSelect, savedPurchase.purchaseDuration, savedPurchase.purchaseDuration);
        durationSelect.value = savedPurchase.purchaseDuration;
      }
      populatePurchaseDetails(savedPurchase);
      restorePurchaseManualFields(savedPurchase);
    }
  }
}

document.getElementById('leadPurchaseType')?.addEventListener('change', event => {
  clearPurchaseValues();
  loadPurchaseItems(event.target.value);
});

document.getElementById('leadPurchaseItem')?.addEventListener('change', event => {
  if (!event.target.value) {
    ['Input.PurchaseCategory', 'Input.PurchaseDescription', 'Input.PurchaseFeatures',
      'Input.PurchasePrice', 'Input.PurchaseTaxRate', 'Input.PurchaseTaxName',
      'Input.PurchaseTax', 'Input.PurchaseTotalPrice', 'Input.PurchaseProjectType',
      'Input.PurchasePlatform', 'Input.PurchaseTechnologyStack'].forEach(field => setLeadFormField(field, ''));
    const taxName = document.getElementById('purchaseTaxName');
    if (taxName) taxName.textContent = '';
    return;
  }
  populatePurchaseDetails();
});

// Opens the modal blank, ready to create a brand-new lead.
function openAddLeadModal() {
  const form = document.getElementById('leadForm');
  if (form) form.reset();
  purchaseItemsRequest++;
  setPurchaseVisibility('');
  clearPurchaseValues();
  const taxName = document.getElementById('purchaseTaxName');
  if (taxName) taxName.textContent = '';
  document.getElementById('leadPurchaseItem')?.replaceChildren(
    Object.assign(document.createElement('option'), { value: '', textContent: 'Select an item' })
  );
  document.getElementById('leadPurchaseDuration')?.replaceChildren(
    Object.assign(document.createElement('option'), { value: '', textContent: 'Select duration' })
  );
  setPurchaseError('');
  setLeadFormField('Input.LeadId', '');
  document.getElementById('leadModalTitle').innerText = 'Add New Lead';
  document.getElementById('leadModalSubtitle').innerText = 'Capture full lead details to add them to your pipeline';
  document.getElementById('leadSaveBtnLabel').innerText = 'Save Lead';
  openModal('addLeadModal');
}

// Opens the modal pre-filled with an existing lead's data for editing.
function openEditLeadModal(lead) {
  setLeadFormField('Input.LeadId', lead.leadId);
  setLeadFormField('Input.LeadName', lead.leadName);
  setLeadFormField('Input.CompanyName', lead.companyName);
  setLeadFormField('Input.MobileNumber', lead.mobileNumber);
  setLeadFormField('Input.Email', lead.email);
  setLeadFormField('Input.Designation', lead.designation);
  setLeadFormField('Input.Location', lead.location);
  setLeadFormField('Input.Address', lead.address);
  setLeadFormField('Input.City', lead.city);
  setLeadFormField('Input.State', lead.state);
  setLeadFormField('Input.Country', lead.country);
  setLeadFormField('Input.Source', lead.source);
  setLeadFormField('Input.LeadStatus', lead.leadStatus);
  setLeadFormField('Input.AssignedTo', lead.assignedTo);
  setLeadFormField('Input.Priority', lead.priority);
  setLeadFormField('Input.FollowUpDate', lead.followUpDate);
  setLeadFormField('Input.Remarks', lead.remarks);
  setLeadFormField('Input.PurchaseType', lead.purchaseType);
  setLeadFormField('Input.PurchaseQuantity', lead.purchaseQuantity);
  setLeadFormField('Input.PurchaseDuration', lead.purchaseDuration);
  setLeadFormField('Input.CustomRequirements', lead.customRequirements);

  document.getElementById('leadModalTitle').innerText = 'Edit Lead';
  document.getElementById('leadModalSubtitle').innerText = `Update details for ${lead.leadName} (${lead.leadId})`;
  document.getElementById('leadSaveBtnLabel').innerText = 'Update Lead';
  openModal('addLeadModal');
  void loadPurchaseItems(lead.purchaseType, lead);
}

async function submitNewLeadToApi(event) {
  const form = event.currentTarget;
  if (form.querySelector('[name="Input.LeadId"]').value) return;

  event.preventDefault();

  const numericFields = new Set([
    'PurchaseItemId',
    'PurchasePrice',
    'PurchaseTaxRate',
    'PurchaseTax',
    'PurchaseTotalPrice',
    'PurchaseQuantity'
  ]);
  const lead = {};
  new FormData(form).forEach((value, key) => {
    if (!key.startsWith('Input.')) return;

    const fieldName = key.substring('Input.'.length);
    const propertyName = fieldName.charAt(0).toLowerCase() + fieldName.slice(1);
    if (numericFields.has(fieldName)) {
      lead[propertyName] = value === '' ? null : Number(value);
    } else if (fieldName === 'ProductPurchaseDetailsIncluded') {
      lead[propertyName] = value === 'true';
    } else {
      lead[propertyName] = value;
    }
  });
  const selectedPurchaseItem = form.querySelector('[name="Input.PurchaseItemId"]')?.selectedOptions[0];
  if (selectedPurchaseItem?.value) {
    lead.purchaseItemName = selectedPurchaseItem.textContent.trim();
  }

  const submitButton = form.querySelector('button[type="submit"]');
  const saveLabel = document.getElementById('leadSaveBtnLabel');
  const originalLabel = saveLabel.textContent;
  submitButton.disabled = true;
  saveLabel.textContent = 'Saving...';

  try {
    const response = await fetch('/api/leads', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      credentials: 'same-origin',
      body: JSON.stringify(lead)
    });

    if (!response.ok) {
      const errorBody = await response.json().catch(() => null);
      throw new Error(errorBody?.message || errorBody?.title || `Unable to save lead (${response.status}).`);
    }

    window.location.reload();
  } catch (error) {
    alert(error.message || 'Unable to save lead. Please try again.');
    submitButton.disabled = false;
    saveLabel.textContent = originalLabel;
  }
}

document.getElementById('leadForm')?.addEventListener('submit', submitNewLeadToApi);

// Confirmation guard for delete forms.
function confirmDeleteLead(leadName) {
  return confirm(`Delete lead "${leadName}"? This action cannot be undone.`);
}

// ===== Lead Details: Tab interface (Call / Follow-up / Requirement / Assign) =====

// Switches the visible tab on the Lead Details page without any page reload.
function switchLeadTab(tabName, scrollToPanel = false) {
  if (!tabName) return;

  document.querySelectorAll('.tab-btn').forEach(btn => {
    btn.classList.toggle('active', btn.getAttribute('data-tab') === tabName);
  });

  document.querySelectorAll('.tab-panel').forEach(panel => {
    panel.classList.toggle('active', panel.id === `tab-${tabName}`);
  });

  if (scrollToPanel) {
    document.getElementById(`tab-${tabName}`)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
}

// Shows/hides the inline "Add Requirement" form within the Requirement tab.
function toggleRequirementForm() {
  const el = document.getElementById('addRequirementForm');
  if (!el) return;
  el.style.display = (el.style.display === 'none' || !el.style.display) ? 'block' : 'none';
}

// Dynamic Requirement Items in Table Format
function addRequirementItem() {
  const tbody = document.getElementById('requirementItemsTbody');
  if (!tbody) return;

  const emptyHint = document.getElementById('reqItemsEmptyHint');
  if (emptyHint) emptyHint.style.display = 'none';

  const row = document.createElement('tr');
  row.className = 'req-item-row';

  row.innerHTML = `
    <td style="text-align:center;font-weight:700;color:var(--brand-700);vertical-align:middle;">
      <span class="req-sno-badge">1</span>
    </td>
    <td>
      <input type="text" name="category" class="req-input" placeholder="Category" />
    </td>
    <td>
      <input type="text" name="items" class="req-input" placeholder="Item" />
    </td>
    <td>
      <input type="text" name="location" class="req-input" placeholder="Location" />
    </td>
    <td>
      <input type="text" inputmode="decimal" name="h1" class="req-input req-dim-input" placeholder="H1" />
    </td>
    <td>
      <input type="text" inputmode="decimal" name="h2" class="req-input req-dim-input" placeholder="H2" />
    </td>
    <td>
      <input type="text" inputmode="decimal" name="h3" class="req-input req-dim-input" placeholder="H3" />
    </td>
    <td>
      <input type="text" inputmode="decimal" name="w1" class="req-input req-dim-input" placeholder="W1" />
    </td>
    <td>
      <input type="text" inputmode="decimal" name="w2" class="req-input req-dim-input" placeholder="W2" />
    </td>
    <td>
      <input type="text" inputmode="decimal" name="w3" class="req-input req-dim-input" placeholder="W3" />
    </td>
    <td>
      <input type="text" name="types" class="req-input" placeholder="Types" />
    </td>
    <td>
      <input type="text" name="topology" class="req-input" placeholder="Topology" />
    </td>
    <td>
      <input type="text" name="glass" class="req-input" placeholder="Glass" />
    </td>
    <td style="text-align:center;vertical-align:middle;">
      <div class="req-img-actions-wrap">
        <!-- 1. Existing Camera Button (Kept unchanged in look) -->
        <button type="button" class="req-file-label req-cam-btn" title="Capture photo with Camera" onclick="openRequirementCamera(this)">
          <i class="bi bi-camera-fill"></i> <span class="req-file-text">+</span>
        </button>

        <!-- 2. Separate Upload Photo Option -->
        <label class="req-file-label req-upload-btn" title="Upload Photo (JPG, JPEG, PNG, WEBP)">
          <i class="bi bi-cloud-arrow-up-fill"></i> <span class="req-file-text">Upload</span>
          <input type="file" class="req-file-input" accept=".jpg,.jpeg,.png,.webp,.gif" onchange="handleReqImageSelect(this)" style="display:none;" />
        </label>

        <!-- Hidden input for base64 / captured camera image -->
        <input type="hidden" name="requirementImageData" class="req-image-data" value="" />

        <!-- 3. Small Image Preview Thumbnail & Remove/Change controls -->
        <div class="req-img-preview-box" style="display:none;">
          <img src="" alt="Preview" class="req-thumb-img" onclick="previewRequirementFullImg(this.src)" title="Click to view full preview" />
          <button type="button" class="req-img-remove-btn" title="Remove selected image" onclick="removeRequirementImage(this)">
            <i class="bi bi-x"></i>
          </button>
        </div>
      </div>
    </td>
    <td style="text-align:center;vertical-align:middle;">
      <button type="button" class="fin-remove-row" style="color:#c81e1e;background:transparent;border:none;cursor:pointer;font-size:14px;padding:4px;" title="Remove this item" onclick="removeRequirementItem(this)">
        <i class="bi bi-trash"></i>
      </button>
    </td>
  `;

  tbody.appendChild(row);
  renumberRequirementItems();
}

function removeRequirementItem(btn) {
  const row = btn.closest('.req-item-row');
  if (row) {
    row.remove();
    renumberRequirementItems();
  }
}

function renumberRequirementItems() {
  const tbody = document.getElementById('requirementItemsTbody');
  if (!tbody) return;
  const rows = tbody.querySelectorAll('.req-item-row');

  const emptyHint = document.getElementById('reqItemsEmptyHint');
  if (emptyHint) {
    emptyHint.style.display = rows.length === 0 ? 'block' : 'none';
  }

  rows.forEach((row, index) => {
    const num = index + 1;
    const badge = row.querySelector('.req-sno-badge');
    if (badge) {
      badge.textContent = num;
    }
    const fileInput = row.querySelector('.req-file-input');
    if (fileInput) {
      fileInput.name = `requirementImage_${index}`;
    }
    const dataInput = row.querySelector('.req-image-data');
    if (dataInput) {
      dataInput.name = `requirementImageData_${index}`;
    }
  });
}

function handleReqImageSelect(input) {
  const row = input.closest('.req-item-row');
  if (!row) return;

  const uploadLabel = input.closest('.req-upload-btn');
  const previewBox = row.querySelector('.req-img-preview-box');
  const thumbImg = row.querySelector('.req-thumb-img');
  const dataInput = row.querySelector('.req-image-data');

  if (input.files && input.files.length > 0) {
    const file = input.files[0];
    const fileName = file.name;
    const ext = fileName.split('.').pop().toLowerCase();
    const validExts = ['jpg', 'jpeg', 'png', 'webp', 'gif'];

    if (!validExts.includes(ext) && !file.type.startsWith('image/')) {
      alert('Please select a valid image format (JPG, JPEG, PNG, or WEBP).');
      input.value = '';
      return;
    }

    const reader = new FileReader();
    reader.onload = function (e) {
      const dataUrl = e.target.result;
      if (thumbImg) thumbImg.src = dataUrl;
      if (dataInput) dataInput.value = dataUrl;
      if (previewBox) previewBox.style.display = 'inline-flex';
      if (uploadLabel) {
        uploadLabel.classList.add('has-file');
        uploadLabel.title = fileName;
      }
    };
    reader.readAsDataURL(file);
  }
}

function removeRequirementImage(btn) {
  const row = btn.closest('.req-item-row');
  if (!row) return;

  const previewBox = row.querySelector('.req-img-preview-box');
  const thumbImg = row.querySelector('.req-thumb-img');
  const fileInput = row.querySelector('.req-file-input');
  const dataInput = row.querySelector('.req-image-data');
  const camBtn = row.querySelector('.req-cam-btn');
  const uploadBtn = row.querySelector('.req-upload-btn');

  if (thumbImg) thumbImg.src = '';
  if (previewBox) previewBox.style.display = 'none';
  if (fileInput) fileInput.value = '';
  if (dataInput) dataInput.value = '';
  if (camBtn) camBtn.classList.remove('has-file');
  if (uploadBtn) {
    uploadBtn.classList.remove('has-file');
    uploadBtn.title = 'Upload Photo (JPG, JPEG, PNG, WEBP)';
  }
}

// ===== Camera Capture Modal Handlers =====
let activeReqRowForCamera = null;
let reqCameraStream = null;
let capturedCameraDataUrl = '';

function openRequirementCamera(btn) {
  activeReqRowForCamera = btn.closest('.req-item-row');
  const modal = document.getElementById('reqCameraModal');
  if (!modal) return;

  const video = document.getElementById('reqCameraVideo');
  const photoPreview = document.getElementById('reqCameraPhotoPreview');
  const captureBtn = document.getElementById('reqCameraCaptureBtn');
  const retakeBtn = document.getElementById('reqCameraRetakeBtn');
  const useBtn = document.getElementById('reqCameraUseBtn');
  const errBox = document.getElementById('reqCameraErrorBox');

  if (photoPreview) photoPreview.style.display = 'none';
  if (video) video.style.display = 'block';
  if (captureBtn) captureBtn.style.display = 'inline-flex';
  if (retakeBtn) retakeBtn.style.display = 'none';
  if (useBtn) useBtn.style.display = 'none';
  if (errBox) errBox.style.display = 'none';

  modal.classList.add('active');
  modal.style.display = 'flex';

  startReqCameraStream();
}

async function startReqCameraStream() {
  const video = document.getElementById('reqCameraVideo');
  const errBox = document.getElementById('reqCameraErrorBox');
  const captureBtn = document.getElementById('reqCameraCaptureBtn');

  if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
    if (errBox) {
      errBox.innerHTML = '<i class="bi bi-exclamation-triangle-fill"></i> Camera API is not supported in this browser or requires a secure context (HTTPS/localhost). Please use the Upload Photo option.';
      errBox.style.display = 'block';
    }
    if (captureBtn) captureBtn.style.display = 'none';
    return;
  }

  try {
    let stream;
    try {
      stream = await navigator.mediaDevices.getUserMedia({
        video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 720 } }
      });
    } catch {
      stream = await navigator.mediaDevices.getUserMedia({ video: true });
    }

    reqCameraStream = stream;
    if (video) {
      video.srcObject = stream;
      video.play();
    }
  } catch (err) {
    console.error('Camera access error:', err);
    if (errBox) {
      errBox.innerHTML = '<i class="bi bi-camera-video-off-fill"></i> Camera access denied or no camera device found. Please grant permissions or use the Upload Photo option.';
      errBox.style.display = 'block';
    }
    if (captureBtn) captureBtn.style.display = 'none';
  }
}

function stopReqCameraStream() {
  if (reqCameraStream) {
    reqCameraStream.getTracks().forEach(track => track.stop());
    reqCameraStream = null;
  }
  const video = document.getElementById('reqCameraVideo');
  if (video) {
    video.srcObject = null;
  }
}

function closeReqCameraModal() {
  stopReqCameraStream();
  const modal = document.getElementById('reqCameraModal');
  if (modal) {
    modal.classList.remove('active');
    modal.style.display = 'none';
  }
  activeReqRowForCamera = null;
  capturedCameraDataUrl = '';
}

function captureReqPhoto() {
  const video = document.getElementById('reqCameraVideo');
  const canvas = document.getElementById('reqCameraCanvas');
  const photoPreview = document.getElementById('reqCameraPhotoPreview');
  const captureBtn = document.getElementById('reqCameraCaptureBtn');
  const retakeBtn = document.getElementById('reqCameraRetakeBtn');
  const useBtn = document.getElementById('reqCameraUseBtn');

  if (!video || !canvas) return;

  const width = video.videoWidth || 640;
  const height = video.videoHeight || 480;
  canvas.width = width;
  canvas.height = height;

  const ctx = canvas.getContext('2d');
  ctx.drawImage(video, 0, 0, width, height);

  capturedCameraDataUrl = canvas.toDataURL('image/jpeg', 0.92);

  if (photoPreview) {
    photoPreview.src = capturedCameraDataUrl;
    photoPreview.style.display = 'block';
  }
  video.style.display = 'none';

  if (captureBtn) captureBtn.style.display = 'none';
  if (retakeBtn) retakeBtn.style.display = 'inline-flex';
  if (useBtn) useBtn.style.display = 'inline-flex';
}

function retakeReqPhoto() {
  const video = document.getElementById('reqCameraVideo');
  const photoPreview = document.getElementById('reqCameraPhotoPreview');
  const captureBtn = document.getElementById('reqCameraCaptureBtn');
  const retakeBtn = document.getElementById('reqCameraRetakeBtn');
  const useBtn = document.getElementById('reqCameraUseBtn');

  if (photoPreview) photoPreview.style.display = 'none';
  if (video) video.style.display = 'block';
  if (captureBtn) captureBtn.style.display = 'inline-flex';
  if (retakeBtn) retakeBtn.style.display = 'none';
  if (useBtn) useBtn.style.display = 'none';
}

function useCapturedReqPhoto() {
  if (!activeReqRowForCamera || !capturedCameraDataUrl) {
    closeReqCameraModal();
    return;
  }

  // Set hidden data input for base64 submission
  const dataInput = activeReqRowForCamera.querySelector('.req-image-data');
  if (dataInput) {
    dataInput.value = capturedCameraDataUrl;
  }

  // Clear file input so base64 takes precedence
  const fileInput = activeReqRowForCamera.querySelector('.req-file-input');
  if (fileInput) {
    fileInput.value = '';
  }

  // Set thumbnail preview
  const thumbImg = activeReqRowForCamera.querySelector('.req-thumb-img');
  const previewBox = activeReqRowForCamera.querySelector('.req-img-preview-box');
  if (thumbImg) {
    thumbImg.src = capturedCameraDataUrl;
  }
  if (previewBox) {
    previewBox.style.display = 'inline-flex';
  }

  const camBtn = activeReqRowForCamera.querySelector('.req-cam-btn');
  if (camBtn) camBtn.classList.add('has-file');

  closeReqCameraModal();
}

function previewRequirementFullImg(src) {
  if (!src) return;
  const modal = document.getElementById('reqImageZoomModal');
  const img = document.getElementById('reqZoomImg');
  if (modal && img) {
    img.src = src;
    modal.classList.add('active');
    modal.style.display = 'flex';
  }
}

function closeReqZoomModal() {
  const modal = document.getElementById('reqImageZoomModal');
  if (modal) {
    modal.classList.remove('active');
    modal.style.display = 'none';
  }
}

window.toggleRequirementForm = toggleRequirementForm;
window.addRequirementItem = addRequirementItem;
window.removeRequirementItem = removeRequirementItem;
window.renumberRequirementItems = renumberRequirementItems;
window.handleReqImageSelect = handleReqImageSelect;
window.removeRequirementImage = removeRequirementImage;
window.openRequirementCamera = openRequirementCamera;
window.closeReqCameraModal = closeReqCameraModal;
window.captureReqPhoto = captureReqPhoto;
window.retakeReqPhoto = retakeReqPhoto;
window.useCapturedReqPhoto = useCapturedReqPhoto;
window.previewRequirementFullImg = previewRequirementFullImg;
window.closeReqZoomModal = closeReqZoomModal;

// ===== Finance tab: Estimation / Quotation / Proposal sub-tabs =====

// Switches the visible Finance sub-tab (Estimation | Quotation | Proposal). Independent of switchLeadTab.
function switchFinanceSubTab(name) {
  if (!name) return;
  document.querySelectorAll('.fin-subtab-btn').forEach(btn => {
    btn.classList.toggle('active', btn.getAttribute('data-subtab') === name);
  });
  document.querySelectorAll('.fin-subpanel').forEach(panel => {
    panel.classList.toggle('active', panel.id === `finsub-${name}`);
  });
}

// Expands/collapses the read-only "View" detail block for a saved finance record.
function toggleFinanceDetail(detailId) {
  const el = document.getElementById(detailId);
  if (el) el.classList.toggle('open');
}

// Appends a new blank Item/Service row to an Estimation or Quotation items table.
function addFinanceItemRow(tbodyId) {
  const tbody = document.getElementById(tbodyId);
  if (!tbody) return;
  const row = document.createElement('tr');
  row.className = 'fin-item-row';
  row.innerHTML =
    '<td><input type="text" name="itemName" placeholder="Item / service name" oninput="recalcFinanceTotals(\'' + tbodyId + '\')" /></td>' +
    '<td><input type="number" name="itemQty" step="0.01" min="0" value="1" oninput="recalcFinanceTotals(\'' + tbodyId + '\')" /></td>' +
    '<td><input type="number" name="itemRate" step="0.01" min="0" value="0" oninput="recalcFinanceTotals(\'' + tbodyId + '\')" /></td>' +
    '<td class="fin-item-amount">0.00</td>' +
    '<td><button type="button" class="fin-remove-row" onclick="this.closest(\'tr\').remove(); recalcFinanceTotals(\'' + tbodyId + '\')"><i class="bi bi-trash"></i></button></td>';
  tbody.appendChild(row);
}

// Recomputes each row's Amount plus the Subtotal / Total preview for an Estimation or Quotation form.
// (Authoritative totals are still recalculated server-side on save.)
function recalcFinanceTotals(tbodyId) {
  const tbody = document.getElementById(tbodyId);
  if (!tbody) return;
  const prefix = tbodyId.replace('ItemsBody', '');

  let subtotal = 0;
  tbody.querySelectorAll('.fin-item-row').forEach(row => {
    const qty = parseFloat(row.querySelector('input[name=itemQty]').value) || 0;
    const rate = parseFloat(row.querySelector('input[name=itemRate]').value) || 0;
    const amt = qty * rate;
    row.querySelector('.fin-item-amount').textContent = amt.toFixed(2);
    subtotal += amt;
  });

  const subtotalEl = document.getElementById(prefix + 'SubtotalDisplay');
  if (subtotalEl) subtotalEl.textContent = subtotal.toFixed(2);

  const discountInput = document.getElementById(prefix + 'Discount');
  const taxInput = document.getElementById(prefix + 'Tax');
  const discount = discountInput ? (parseFloat(discountInput.value) || 0) : 0;
  const tax = taxInput ? (parseFloat(taxInput.value) || 0) : 0;

  const totalEl = document.getElementById(prefix + 'TotalDisplay');
  if (totalEl) totalEl.textContent = (subtotal - discount + tax).toFixed(2);
}

// Resets and opens an Estimation/Quotation/Proposal form for creating a brand-new record.
function newFinanceForm(kind) {
  const form = document.getElementById(kind + 'Form');
  if (!form) return;
  form.style.display = 'block';
  document.getElementById(kind + 'EditingNumber').value = '';
  document.getElementById(kind + 'FormTitle').textContent = 'New ' + capitalize(kind);
  document.getElementById(kind + 'NumberDisplay').textContent = 'Auto-generated on save';

  form.querySelectorAll('input[type=text], input[type=number], input[type=date], textarea').forEach(el => {
    if (el.name !== 'leadId') el.value = '';
  });
  const dateEl = document.getElementById(kind + 'Date');
  if (dateEl) dateEl.value = new Date().toISOString().slice(0, 10);
  const statusEl = document.getElementById(kind + 'Status');
  if (statusEl) statusEl.value = 'Draft';

  resetFinanceAttachment(kind);

  const tbody = document.getElementById(kind + 'ItemsBody');
  if (tbody) {
    tbody.innerHTML = '';
    addFinanceItemRow(kind + 'ItemsBody');
    recalcFinanceTotals(kind + 'ItemsBody');
  }

  form.scrollIntoView({ behavior: 'smooth', block: 'start' });
}

// Hides an Estimation/Quotation/Proposal form (Cancel button).
function cancelFinanceForm(kind) {
  const form = document.getElementById(kind + 'Form');
  if (form) form.style.display = 'none';
}

// Populates an Estimation/Quotation/Proposal form with a saved record's data for editing.
// Reads the record's JSON payload embedded on the page (script#{kind}-json-{number}).
function editFinanceRecord(kind, number) {
  const dataEl = document.getElementById(kind + '-json-' + number);
  if (!dataEl) return;
  const d = JSON.parse(dataEl.textContent);

  const form = document.getElementById(kind + 'Form');
  form.style.display = 'block';
  document.getElementById(kind + 'EditingNumber').value = d.Number;
  document.getElementById(kind + 'FormTitle').textContent = 'Edit ' + capitalize(kind) + ' — ' + d.Number;
  document.getElementById(kind + 'NumberDisplay').textContent = d.Number;

  setVal(kind + 'Date', d.Date);
  setVal(kind + 'ProjectRequirement', d.ProjectRequirement);
  setVal(kind + 'Terms', d.TermsConditions);
  setVal(kind + 'Notes', d.Notes || d.Description || '');
  setVal(kind + 'Status', d.Status);
  setVal(kind + 'ValidUntil', d.ValidUntil);
  setVal(kind + 'Discount', d.Discount);
  setVal(kind + 'Tax', d.Tax);

  // Proposal-only fields
  setVal(kind + 'Title', d.Title);
  setVal(kind + 'ScopeOfWork', d.ScopeOfWork);
  setVal(kind + 'Description', d.Description);
  setVal(kind + 'Deliverables', d.Deliverables);
  setVal(kind + 'Timeline', d.Timeline);
  setVal(kind + 'Budget', d.Budget);

  resetFinanceAttachment(kind);
  if (d.AttachmentPath) {
    const currentBox = document.getElementById(kind + 'CurrentAttachment');
    const currentLink = document.getElementById(kind + 'CurrentAttachmentLink');
    if (currentBox && currentLink) {
      currentLink.href = d.AttachmentPath;
      currentLink.textContent = d.AttachmentFileName || 'Attached file';
      currentBox.style.display = 'flex';
    }
  }

  const tbody = document.getElementById(kind + 'ItemsBody');
  if (tbody) {
    tbody.innerHTML = '';
    (d.Items || []).forEach(it => {
      addFinanceItemRow(kind + 'ItemsBody');
      const row = tbody.lastElementChild;
      row.querySelector('input[name=itemName]').value = it.ItemName;
      row.querySelector('input[name=itemQty]').value = it.Quantity;
      row.querySelector('input[name=itemRate]').value = it.Rate;
    });
    if ((d.Items || []).length === 0) addFinanceItemRow(kind + 'ItemsBody');
    recalcFinanceTotals(kind + 'ItemsBody');
  }

  form.scrollIntoView({ behavior: 'smooth', block: 'start' });
}

function setVal(id, val) {
  const el = document.getElementById(id);
  if (el && val !== undefined && val !== null) el.value = val;
}

function capitalize(s) {
  return s.charAt(0).toUpperCase() + s.slice(1);
}

// Shows the picked file's name next to the "Choose File" button on a Finance form.
function previewFinanceAttachment(input, kind) {
  const nameEl = document.getElementById(kind + 'AttachmentFileName');
  if (!nameEl) return;
  nameEl.textContent = (input.files && input.files.length > 0) ? input.files[0].name : 'No file chosen';
}

// Clears the file input and any "current attachment" preview on a Finance form
// (called when opening a blank form and before populating an edit).
function resetFinanceAttachment(kind) {
  const fileInput = document.getElementById(kind + 'Attachment');
  if (fileInput) fileInput.value = '';
  const nameEl = document.getElementById(kind + 'AttachmentFileName');
  if (nameEl) nameEl.textContent = 'No file chosen';
  const currentBox = document.getElementById(kind + 'CurrentAttachment');
  if (currentBox) currentBox.style.display = 'none';
}

// Sidebar dropdown (Finance): opens/closes the submenu and keeps aria-expanded in sync.
function toggleSidebarGroup(btn) {
  const group = btn.closest('.sidebar-group');
  if (!group) return;
  const isOpen = group.classList.toggle('open');
  btn.setAttribute('aria-expanded', isOpen ? 'true' : 'false');
}
