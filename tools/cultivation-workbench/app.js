const byId = (id) => document.getElementById(id);
const detail = byId("detail");
const toolbar = byId("toolbar");
const workspace = byId("workspace-content");
const escape = (value) => String(value ?? "").replace(/[&<>"']/g, (char) => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;",
})[char]);
const focusNames = { 攻击: "攻击", 防御: "防御", 运转: "运转", Buff: "增益" };
const tone = { 攻击: "attack", 防御: "defense", 运转: "flow", Buff: "buff" };
const nodeNames = { fixed: "固定卡", draft: "Tag 抽取", note: "设计节点" };
const focusName = (focus) => focusNames[focus] ?? focus ?? "";
const methodName = (method) => method.name || (method.element ?
    method.element + "系" + focusName(method.focus) : focusName(method.focus) || "未命名功法");
const badge = (label, kind = "") => '<span class="badge ' + kind + '">' + escape(label) + "</span>";
const tags = (labels = []) => labels.map((label) => badge(label, "tag")).join("");
const detailButton = (route, body, className = "") =>
    '<button type="button" class="' + className + '" data-detail="' + escape(route) + '">' + body + "</button>";
const methodRoute = (method) => "method/" + encodeURIComponent(method.id);
const nodeRoute = (method, index) => "node/" + encodeURIComponent(method.id) + "/" + (index + 1);
const cardRoute = (card) => "card/" + encodeURIComponent(card.id);
const includes = (terms, query) => terms.filter(Boolean).join(" ").toLowerCase().includes(query.trim().toLowerCase());

let model;
let methodsById;
let cardsById;
let cardReferences;
let candidatesByNode;
let shownIds;
let view = "showcase";
const filters = { element: "", focus: "", type: "", search: "" };
const openGroups = new Set(["five-elements:金"]);
let detailText = "";
let returnFocus;

// 每张定义只入库一次。固定引用和符合标签的抽取候选都按节点反查。
function indexCards() {
    cardReferences = new Map(model.cards.map((card) => [card.id, []]));
    candidatesByNode = new Map();
    for (const method of model.methods) {
        method.nodes.forEach((node, index) => {
            if (node.type === "fixed") {
                cardReferences.get(node.cardId)?.push({ method, index, type: "fixed" });
            }
            if (node.type === "draft") {
                const matched = model.cards.filter((card) => card.inDraftPool && node.tags.length &&
                    (!node.poolElement || node.poolElement === card.element) &&
                    node.tags.every((tag) => card.tags.includes(tag)));
                candidatesByNode.set(node, matched);
                matched.forEach((card) => cardReferences.get(card.id).push({ method, index, type: "draft" }));
            }
        });
    }
}

function optionList(label, name, options, focus = false) {
    return '<label class="filter">' + label + '<select data-filter="' + name + '"><option value="">全部</option>' +
        options.map((option) => '<option value="' + escape(option) + '"' +
            (filters[name] === option ? " selected" : "") + ">" +
            escape(focus ? focusName(option) : (name === "type" ? nodeNames[option] : option)) + "</option>").join("") +
        "</select></label>";
}

function renderToolbar() {
    const categories = [...new Set([...model.focuses, ...model.methods.map((m) => m.focus), ...model.cards.map((c) => c.category)])]
        .filter(Boolean);
    const types = [...new Set(model.methods.flatMap((method) => method.nodes.map((node) => node.type)))];
    toolbar.innerHTML = '<div class="filters">' + optionList("五行", "element", model.elements) +
        optionList(view === "library" ? "类别" : "功法侧重", "focus", categories, true) +
        (view === "library" ? "" : optionList("节点类型", "type", types)) +
        '<label class="search"><span class="search-icon" aria-hidden="true"></span><span class="sr-only">搜索</span>' +
        '<input type="search" data-filter="search" value="' + escape(filters.search) + '" placeholder="' +
        (view === "library" ? "搜索卡牌、标签" : "搜索功法、卡牌、标签") + '"></label></div>' +
        '<div class="actions">' + (view === "showcase" ? '<button class="button" data-select>选择功法</button>' : "") +
        '<button class="button primary" data-copy="view">复制' + (view === "showcase" ? "本次展示" : "当前视图") +
        "</button></div>";
}

function visibleMethods(methods) {
    return methods.filter((method) => (!filters.element || method.element === filters.element) &&
        (!filters.focus || method.focus === filters.focus) &&
        (!filters.type || method.nodes.some((node) => node.type === filters.type)) &&
        includes([methodName(method), method.element, method.focus, focusName(method.focus), method.path, method.realm,
            ...method.nodes.flatMap((node) => [cardsById.get(node.cardId)?.name, node.title, ...(node.tags ?? [])])], filters.search));
}

function renderNode(method, node, index) {
    const card = cardsById.get(node.cardId);
    const body = node.type === "fixed" ?
        '<span class="node-heading"><strong>' + escape(card?.name ?? "卡牌待补") + "</strong>" +
            badge(card?.cost ?? "固定", "cost") + '</span><span class="node-effect">' + escape(card?.effect) + "</span>" :
        node.type === "draft" ? '<span class="node-heading"><strong>Tag 抽取</strong>' +
            badge("抽" + node.draw + "选" + node.pick, "draft-tag") + '</span><span class="tag-list">' + tags(node.tags) + "</span>" :
            '<span class="node-heading"><strong>' + escape(node.title ?? "设计节点") +
            '</strong></span><span class="node-effect">' + escape(node.effect) + "</span>";
    return detailButton(nodeRoute(method, index),
        '<span class="node-index">' + (index + 1) + '</span><span class="node-body">' + body + "</span>",
        "node " + node.type);
}

function renderMethod(method) {
    const nodes = method.nodes.map((node, index) =>
        filters.type && node.type !== filters.type ? "" : renderNode(method, node, index)).join("");
    const header = '<span class="method-meta">' + escape(
        [method.element ? method.element + "系" : "", method.path, method.realm].filter(Boolean).join(" · ")) +
        '</span><strong class="method-name">' + escape(methodName(method)) + "</strong>" +
        badge(focusName(method.focus) || "待定", "focus") + '<span class="detail-cue" aria-hidden="true">›</span>';
    return '<article class="method ' + (tone[method.focus] ?? "neutral") + (method.nodes.length ? "" : " template") + '">' +
        detailButton(methodRoute(method), header, "method-header") +
        (nodes ? '<div class="nodes">' + nodes + "</div>" :
            '<div class="template-empty">' + escape(method.status || "节点待定") + "</div>") + "</article>";
}

function grid(methods) {
    const columns = methods.length === 6 ? 3 : Math.max(1, Math.min(4, methods.length));
    return '<div class="method-grid columns-' + columns + '">' + methods.map(renderMethod).join("") + "</div>";
}

function empty(message) {
    return '<p class="empty-state">' + escape(message) + "</p>";
}

function renderCatalog() {
    const inView = visibleMethods(model.methods);
    return model.groups.map((group) => {
        const elements = group.byElement ? model.elements : [null];
        const rows = elements.filter((element) => !element || !filters.element || filters.element === element).map((element) => {
            const key = group.id + ":" + (element ?? "");
            const methods = inView.filter((method) => method.groupId === group.id && (!element || element === method.element));
            const described = methods.filter((method) => method.nodes.length).length;
            const summary = described + " 本有节点" + (methods.length > described ? " · " + (methods.length - described) + " 个空位" : "");
            const expanded = openGroups.has(key) || Boolean(filters.search || filters.focus || filters.type || filters.element);
            return '<details class="catalog-row" data-group="' + escape(key) + '"' + (expanded ? " open" : "") +
                '><summary><span class="element-mark" data-element="' + escape(element) + '">' + escape(element ?? "法") +
                "</span><strong>" + escape(element ? element + "系" : group.name) +
                '</strong><span class="row-summary">' + summary + '</span><span class="chevron" aria-hidden="true"></span></summary>' +
                (methods.length ? grid(methods) : empty("暂无符合条件的功法。")) + "</details>";
        }).join("");
        return rows && '<section class="catalog-group" aria-label="' + escape(group.name) + '">' + rows + "</section>";
    }).join("");
}

function visibleCards() {
    return model.cards.filter((card) => (!filters.element || filters.element === card.element) &&
        (!filters.focus || filters.focus === card.category) &&
        includes([card.name, card.effect, card.category, focusName(card.category), ...card.tags], filters.search));
}

function renderLibrary(cards) {
    if (!cards.length) return empty("暂无符合条件的卡牌。");
    return '<div class="library-wrap"><table class="library"><thead><tr><th>卡牌</th><th>费用</th><th>效果</th>' +
        "<th>Tag</th><th>引用功法</th></tr></thead><tbody>" + cards.map((card) => {
        const refs = cardReferences.get(card.id);
        const methods = new Map(refs.map(({ method }) => [method.id, method]));
        const names = [...methods.values()].map(methodName);
        return "<tr><td>" + detailButton(cardRoute(card), "<strong>" + escape(card.name) + "</strong>", "text-button") +
            '<small>' + escape(focusName(card.category)) + (card.inDraftPool ? " · 可抽取" : "") + "</small></td><td>" +
            escape(card.cost) + "</td><td>" + escape(card.effect) + '</td><td><div class="tag-list">' + tags(card.tags) +
            '</div></td><td><span class="reference-names">' + escape(names.join("、") || "—") + "</span></td></tr>";
    }).join("") + "</tbody></table></div>";
}

function render() {
    const shown = shownIds.map((id) => methodsById.get(id)).filter(Boolean);
    const displayed = view === "showcase" ? visibleMethods(shown) : visibleMethods(model.methods);
    const library = visibleCards();
    const active = displayed.filter((method) => method.name || method.nodes.length);
    const nodes = active.flatMap((method) => method.nodes.filter((node) => !filters.type || node.type === filters.type));
    const refs = new Set(nodes.flatMap((node) => node.type === "fixed" ?
        [node.cardId] : (candidatesByNode.get(node) ?? []).map((card) => card.id)));
    byId("stats").innerHTML = (view === "library" ? [[library.length, "卡牌定义"], [library.filter((c) => c.inDraftPool).length, "可抽取"]] :
        [[active.length, "本功法"], [nodes.length, "个解锁节点"], [refs.size, "张关联卡牌"]]).map(([value, label]) =>
        "<div><strong>" + value + "</strong><span>" + label + "</span></div>").join("");
    workspace.innerHTML = view === "library" ? renderLibrary(library) : view === "catalog" ? renderCatalog() :
        displayed.length ? grid(displayed) : empty("当前筛选下没有可展示的功法。");
}

function setView(next) {
    view = next;
    document.querySelectorAll("nav [data-view]").forEach((button) => {
        if (button.dataset.view === view) button.setAttribute("aria-current", "page");
        else button.removeAttribute("aria-current");
    });
    byId("page-title").textContent = view === "catalog" ? "功法目录" : view === "library" ? "卡牌库" :
        shownIds.join(",") === model.showcase.methodIds.join(",") ? model.showcase.title : "本次展示";
    renderToolbar();
    render();
}

function nodeLine(node, index) {
    const card = cardsById.get(node.cardId);
    const text = node.type === "fixed" ? [card?.name, card?.cost, card?.effect].filter(Boolean).join(" · ") :
        node.type === "draft" ? "抽" + node.draw + "选" + node.pick + " · Tag " + node.tags.join(" + ") :
            [node.title, node.effect].filter(Boolean).join(" · ");
    return "- 节点 " + (index + 1) + " · " + nodeNames[node.type] + " · " + text;
}

function methodText(method, nodeType = "") {
    return ["### " + methodName(method), [focusName(method.focus), method.status].filter(Boolean).join(" · "),
        ...method.nodes.map((node, index) => !nodeType || node.type === nodeType ? nodeLine(node, index) : ""),
        method.notes].filter(Boolean).join("\n");
}

function nodeReferences(refs) {
    return '<div class="reference-list">' + refs.map(({ method, index }) => detailButton(nodeRoute(method, index),
        escape(methodName(method)) + badge("节点 " + (index + 1), "tag"), "reference-link")).join("") + "</div>";
}

function cardSummary(card) {
    return '<div class="card-summary"><div class="tag-list">' +
        badge(card.cost, "cost") + badge(focusName(card.category), "tag") + tags(card.tags) +
        '</div><p class="effect">' + escape(card.effect) + "</p></div>" +
        (card.notes ? '<p class="detail-note">' + escape(card.notes) + "</p>" : "");
}

function openDetail(route, syncHash = true) {
    const [kind, id, position] = route.split("/");
    let identifier;
    try { identifier = decodeURIComponent(id ?? ""); } catch { return false; }
    const method = methodsById.get(identifier);
    const card = cardsById.get(identifier);
    const node = method?.nodes[Number(position) - 1];
    let title;
    let eyebrow;
    let body;
    if (kind === "method" && method) {
        title = methodName(method);
        eyebrow = [focusName(method.focus), method.status].filter(Boolean).join(" · ");
        body = (method.notes ? '<p class="detail-note">' + escape(method.notes) + "</p>" : "") +
            (method.nodes.length ? '<div class="nodes">' + method.nodes.map((item, index) => renderNode(method, item, index)).join("") +
                "</div>" : empty("暂无解锁节点。"));
        detailText = methodText(method);
    } else if (kind === "node" && node) {
        const fixedCard = cardsById.get(node.cardId);
        eyebrow = methodName(method) + " · 节点 " + position;
        title = fixedCard?.name ?? node.title ?? nodeNames[node.type];
        detailText = "### " + eyebrow + "\n" + method.status + "\n" + nodeLine(node, Number(position) - 1);
        if (node.type === "fixed" && fixedCard) {
            body = cardSummary(fixedCard) + detailButton(cardRoute(fixedCard), "查看卡牌与引用", "button");
        } else if (node.type === "draft") {
            const matches = candidatesByNode.get(node);
            body = '<div class="tag-list">' + badge("抽" + node.draw + "选" + node.pick, "draft-tag") + tags(node.tags) + "</div>" +
                '<p class="detail-note">同时匹配所列 Tag' + (node.poolElement ? " · " + escape(node.poolElement) + "系卡池" : "") + "</p>" +
                '<div class="section-heading"><h3>匹配候选</h3>' + badge(matches.length + " 张", "tag") + "</div>" +
                (matches.length < node.draw ? '<p class="notice">当前卡库还差 ' + (node.draw - matches.length) + " 张候选。</p>" : "") +
                '<div class="reference-list">' + matches.map((match) => detailButton(cardRoute(match),
                    escape(match.name) + badge(match.cost, "cost"), "reference-link")).join("") + "</div>";
            detailText += "\n- 当前候选 · " + (matches.map((match) => match.name).join("、") || "暂无");
        } else {
            body = '<p class="effect">' + escape(node.effect ?? "") + "</p>";
        }
        if (node.notes) body += '<p class="detail-note">' + escape(node.notes) + "</p>";
        body += detailButton(methodRoute(method), "查看整本功法", "button detail-back");
    } else if (kind === "card" && card) {
        title = card.name;
        eyebrow = "卡牌库 · " + (card.status || model.status);
        const refs = cardReferences.get(card.id);
        const fixed = refs.filter((ref) => ref.type === "fixed");
        const draft = refs.filter((ref) => ref.type === "draft");
        body = cardSummary(card) + "<h3>固定引用</h3>" + (fixed.length ? nodeReferences(fixed) : '<p class="detail-note">暂无</p>') +
            "<h3>抽取候选</h3>" + (draft.length ? nodeReferences(draft) : '<p class="detail-note">暂无</p>');
        detailText = ["### " + card.name, card.cost + " · " + focusName(card.category), card.effect,
            "Tag " + card.tags.join(" + "), ...refs.map((ref) =>
                "- " + methodName(ref.method) + " · 节点 " + (ref.index + 1) + " · " + nodeNames[ref.type]), card.notes]
            .filter(Boolean).join("\n");
    } else return false;
    byId("detail-content").innerHTML = '<div class="drawer-head"><div><p class="eyebrow">' +
        escape(eyebrow) + '</p><h2 id="detail-title">' + escape(title) +
        '</h2></div><button type="button" class="icon-button" data-close aria-label="关闭">×</button></div>' +
        '<div class="drawer-body">' + body + '</div><div class="drawer-footer"><button class="button primary" data-copy="detail">' +
        "复制讨论内容</button></div>";
    if (!detail.open) {
        returnFocus = document.activeElement;
        detail.showModal();
    } else detail.querySelector("[data-close]").focus();
    detail.scrollTop = 0;
    if (syncHash) history.replaceState(null, "", "#" + route);
    return true;
}

let toastTimeout;
async function copy(content) {
    try {
        await navigator.clipboard.writeText(content);
        byId("toast").textContent = "已复制，可粘贴到聊天";
        byId("toast").classList.add("shown");
        clearTimeout(toastTimeout);
        toastTimeout = setTimeout(() => byId("toast").classList.remove("shown"), 2500);
    } catch {
        const dialog = byId("copy-dialog");
        const field = dialog.querySelector("textarea");
        field.value = content;
        dialog.showModal();
        field.select();
    }
}

function copyView() {
    const title = byId("page-title").textContent;
    const lines = view === "library" ? visibleCards().map((card) =>
        "- " + card.name + " · " + card.cost + " · " + card.effect + " · Tag " + card.tags.join(" + ")) :
        visibleMethods(view === "catalog" ? model.methods : shownIds.map((id) => methodsById.get(id)))
            .filter((method) => method.name || method.nodes.length).map((method) => methodText(method, filters.type));
    copy(["## " + title, model.status, ...lines].join("\n\n"));
}

function openSelection() {
    const options = model.methods.filter((method) => method.name || method.nodes.length);
    byId("selection-list").innerHTML = options.map((method) => '<label><input type="checkbox" name="method" value="' +
        escape(method.id) + '"' + (shownIds.includes(method.id) ? " checked" : "") + "> <strong>" +
        escape(methodName(method)) + "</strong>" + badge(focusName(method.focus), "tag") + "</label>").join("") ||
        empty("目录中暂无已命名功法。");
    byId("selection").showModal();
}

function setLocation() {
    const hash = location.hash.slice(1);
    if (hash && openDetail(hash, false)) return;
    if (detail.open) detail.close();
    setView(["catalog", "library"].includes(hash) ? hash : "showcase");
}

document.addEventListener("click", (event) => {
    const target = event.target.closest("[data-view], [data-detail], [data-close], [data-copy], [data-select]");
    if (!target || !model) return;
    if (target.dataset.view) {
        event.preventDefault();
        const next = target.dataset.view;
        Object.keys(filters).forEach((key) => { filters[key] = ""; });
        setView(next);
        history.replaceState(null, "", next === "showcase" ? location.pathname + location.search : "#" + next);
    } else if (target.dataset.detail) openDetail(target.dataset.detail);
    else if (target.hasAttribute("data-close")) target.closest("dialog").close();
    else if (target.dataset.copy === "detail") copy(detailText);
    else if (target.dataset.copy === "view") copyView();
    else if (target.hasAttribute("data-select")) openSelection();
});
toolbar.addEventListener("input", (event) => {
    const key = event.target.dataset.filter;
    if (key) {
        filters[key] = event.target.value;
        render();
    }
});
workspace.addEventListener("toggle", (event) => {
    const { target } = event;
    if (!target.dataset.group || !target.isConnected) return;
    if (target.open) openGroups.add(target.dataset.group);
    else openGroups.delete(target.dataset.group);
}, true);
byId("selection-form").addEventListener("submit", (event) => {
    event.preventDefault();
    shownIds = new FormData(event.target).getAll("method");
    const url = new URL(location.href);
    url.searchParams.delete("show");
    if (shownIds.join(",") !== model.showcase.methodIds.join(",")) {
        for (const id of shownIds.length ? shownIds : [""]) url.searchParams.append("show", id);
    }
    history.replaceState(null, "", url);
    byId("selection").close();
    Object.keys(filters).forEach((key) => { filters[key] = ""; });
    setView("showcase");
    toolbar.querySelector("[data-select]").focus();
});
detail.addEventListener("close", () => {
    if (/^#(card|method|node)\//.test(location.hash)) {
        history.replaceState(null, "", view === "showcase" ? location.pathname + location.search : "#" + view);
    }
    returnFocus?.focus();
});
detail.addEventListener("click", (event) => { if (event.target === detail) detail.close(); });
window.addEventListener("hashchange", setLocation);

try {
    const response = await fetch("data.json", { cache: "no-cache" });
    if (!response.ok) throw new Error("data.json · HTTP " + response.status);
    model = await response.json();
    methodsById = new Map(model.methods.map((method) => [method.id, method]));
    cardsById = new Map(model.cards.map((card) => [card.id, card]));
    const params = new URLSearchParams(location.search);
    const requested = params.has("show") ? params.getAll("show") : model.showcase.methodIds;
    shownIds = [...new Set(requested)].filter((id) => methodsById.has(id));
    indexCards();
    byId("draft-status").textContent = model.status;
    byId("library-count").textContent = cardsById.size;
    setView("showcase");
    setLocation();
} catch (error) {
    console.error(error);
    workspace.innerHTML = empty("读取功法数据失败。请通过本地 HTTP 服务打开，并检查 data.json。");
}
