// extractor/extract-props.ts
import { createRequire } from "node:module";
import * as fs from "node:fs";
import * as path from "node:path";
var Skipped = class extends Error {
  constructor(reason, detail) {
    super(reason);
    this.reason = reason;
    this.detail = detail;
  }
  reason;
  detail;
};
var FrameworkPackages = {
  react: ["@types/react", "@types/react-dom", "csstype", "@types/prop-types"],
  preact: ["preact", "csstype"],
  solid: ["solid-js", "csstype"],
  // @vue/reactivity so a `Ref` counts as the framework's; runtime-dom owns the DOM attributes a component spreads.
  vue: ["vue", "@vue/runtime-core", "@vue/runtime-dom", "@vue/reactivity", "@vue/shared", "csstype"],
  // svelte/elements.d.ts belongs to the svelte package, so its attributes are inherited — unless a component
  // redeclares one in its own file, which is how ownership is decided: by declaration, not by where a type came from.
  svelte: ["svelte", "csstype"],
  // A Lit element's base classes: ReactiveElement's and LitElement's members are the framework's, not the element's.
  lit: ["lit", "lit-element", "lit-html", "@lit/reactive-element"],
  angular: ["@angular/core", "@angular/common", "rxjs"]
};
var NodeTypeNames = /* @__PURE__ */ new Set([
  "ReactNode",
  "ReactElement",
  "ReactPortal",
  "Element",
  "JSXElement",
  "ComponentChildren",
  "ComponentChild",
  "VNode",
  "Children",
  "Snippet"
]);
var RefTypeNames = /* @__PURE__ */ new Set(["Ref", "RefObject", "RefCallback", "LegacyRef", "ForwardedRef", "MutableRefObject"]);
var MaxDepth = 4;
var MaxEnumValues = 64;
function main() {
  const requestPath = process.argv[2];
  if (!requestPath) {
    process.stderr.write("usage: rask-extract-props <request.json>\n");
    process.exit(2);
  }
  const request = JSON.parse(fs.readFileSync(requestPath, "utf8"));
  const require2 = createRequire(import.meta.url);
  const ts = require2(request.typescript);
  const results = [];
  const byRuntime = /* @__PURE__ */ new Map();
  for (const island of request.islands) {
    if (!FrameworkPackages[island.runtime]) {
      results.push({
        name: island.name,
        ok: false,
        code: "runtime-unsupported",
        message: `Rask cannot extract props for the '${island.runtime}' runtime yet.`
      });
      continue;
    }
    const list = byRuntime.get(island.runtime) ?? [];
    list.push(island);
    byRuntime.set(island.runtime, list);
  }
  for (const [runtime, islands] of [...byRuntime].sort(([a], [b]) => a.localeCompare(b))) {
    results.push(...extractRuntime(ts, request.projectDirectory, runtime, islands));
  }
  results.sort((a, b) => a.name.localeCompare(b.name));
  fs.writeFileSync(path.join(path.dirname(requestPath), "result.json"), JSON.stringify(results, null, 2) + "\n");
}
function extractRuntime(ts, projectDirectory, runtime, islands) {
  const probePath = path.join(projectDirectory, "__rask_props_probe__.ts");
  const probeText = islands.map((island, i) => probeLines(island, i)).join("") + (runtime === "lit" ? "export type __rask_tag_map = HTMLElementTagNameMap;\n" : "");
  const options = {
    strict: true,
    noEmit: true,
    skipLibCheck: true,
    target: ts.ScriptTarget.ES2022,
    module: ts.ModuleKind.ESNext,
    moduleResolution: ts.ModuleResolutionKind.Bundler,
    esModuleInterop: true,
    allowSyntheticDefaultImports: true,
    jsx: ts.JsxEmit.Preserve,
    // No ambient @types: every one would load globally and pour its declarations into the checker.
    types: [],
    lib: ["lib.es2022.d.ts", "lib.dom.d.ts", "lib.dom.iterable.d.ts"],
    customConditions: runtime === "solid" ? ["solid"] : runtime === "svelte" ? ["svelte"] : void 0
  };
  const host = ts.createCompilerHost(options, true);
  const getSourceFile = host.getSourceFile.bind(host);
  host.getSourceFile = (fileName, languageVersion, onError, shouldCreate) => path.resolve(fileName) === probePath ? ts.createSourceFile(fileName, probeText, languageVersion, true) : getSourceFile(fileName, languageVersion, onError, shouldCreate);
  const fileExists = host.fileExists.bind(host);
  host.fileExists = (fileName) => path.resolve(fileName) === probePath || fileExists(fileName);
  const readFile = host.readFile.bind(host);
  host.readFile = (fileName) => path.resolve(fileName) === probePath ? probeText : readFile(fileName);
  const program = ts.createProgram({ rootNames: [probePath], options, host });
  const checker = program.getTypeChecker();
  const probe = program.getSourceFile(probePath);
  const tagMap = probe.statements.find((s) => ts.isTypeAliasDeclaration(s) && s.name.text === "__rask_tag_map");
  return islands.map((island, i) => {
    try {
      const snapshot = runtime === "lit" ? extractLit(ts, program, checker, island, probeNode(ts, probe, i), tagMap, probe) : runtime === "angular" ? extractAngular(ts, program, checker, island, importOf(ts, probe, i)) : extractIsland(ts, program, checker, runtime, island, importOf(ts, probe, i));
      fs.mkdirSync(path.dirname(island.out), { recursive: true });
      fs.writeFileSync(island.out, snapshot);
      return { name: island.name, ok: true };
    } catch (error) {
      if (error instanceof IslandError) {
        return { name: island.name, ok: false, code: error.code, message: error.message };
      }
      return { name: island.name, ok: false, code: "extractor-crashed", message: String(error) };
    }
  });
}
var IslandError = class extends Error {
  constructor(code, message) {
    super(message);
    this.code = code;
  }
  code;
};
function extractIsland(ts, program, checker, runtime, island, declaration) {
  const binding = importedName(ts, declaration);
  if (!binding) {
    throw new IslandError("module-not-found", `'${island.module}' could not be imported.`);
  }
  const resolved = checker.getSymbolAtLocation(binding);
  const target = resolved && resolved.flags & ts.SymbolFlags.Alias ? checker.getAliasedSymbol(resolved) : resolved;
  if (!target || target.flags & ts.SymbolFlags.Alias || !target.declarations?.length) {
    const found = moduleResolves(ts, program, island.module);
    throw found ? new IslandError(
      "export-not-found",
      `'${island.module}' has no ${island.export === "default" ? "default export" : `export named '${island.export}'`}.`
    ) : new IslandError(
      "module-not-found",
      `'${island.module}' could not be resolved from the project \u2014 install it (npm install ${packageOf(island.module)}).`
    );
  }
  let componentType = checker.getTypeOfSymbolAtLocation(target, binding);
  for (const segment of island.export.split(".").slice(1)) {
    const member = componentType.getProperty(segment);
    if (!member) {
      throw new IslandError("export-not-found", `'${island.module}#${island.export}' has no member '${segment}'.`);
    }
    componentType = checker.getTypeOfSymbol(member);
  }
  const propsType = propsOf(ts, checker, componentType, runtime);
  if (!propsType) {
    throw new IslandError(
      "not-a-component",
      `${island.export === "default" ? "The default export" : `'${island.export}'`} of '${island.module}' is not a ${runtime} component: it has no call signature taking props.`
    );
  }
  const walker = new TypeWalker(ts, checker, runtime);
  const props = [];
  const skipped = [];
  for (const { name, symbols, required, type: propertyType } of propertiesOf(ts, checker, propsType)) {
    const property = symbols[0];
    if (name === "key" || name === "ref") {
      continue;
    }
    if (runtime === "svelte" && name.startsWith("$$")) {
      continue;
    }
    if (name.startsWith("$")) {
      skipped.push({ name, reason: "unsupported", detail: "a name starting with '$' is reserved by the props wire" });
      continue;
    }
    if (symbols.every((symbol) => walker.isInherited(symbol))) {
      continue;
    }
    try {
      const type = walker.serialize(propertyType, 0, true);
      const doc = docOf(ts, checker, property);
      const fallback = defaultOf(property);
      props.push({
        name,
        required,
        ...doc ? { doc } : {},
        ...fallback ? { default: fallback } : {},
        type
      });
    } catch (error) {
      if (error instanceof Skipped) {
        const reason = error.reason === "snippet" && name === "children" ? "node" : error.reason;
        skipped.push(error.detail ? { name, reason, detail: error.detail } : { name, reason });
        continue;
      }
      throw error;
    }
  }
  if (runtime === "vue") {
    synthesizeEmits(ts, checker, componentType, walker, props, skipped);
  }
  if (runtime === "svelte") {
    legacyEvents(ts, checker, componentType, propsType, skipped);
  }
  const content = contentOf(ts, checker, runtime, componentType, propsType, skipped);
  return snapshotText(runtime, island, packageInfo(island.module, target), null, content, props, skipped, walker);
}
function snapshotText(runtime, island, pkg, tag, content, props, skipped, walker) {
  props.sort((a, b) => compare(a.name, b.name));
  skipped.sort((a, b) => compare(a.name, b.name));
  const snapshot = {
    schema: 1,
    runtime,
    module: island.module,
    export: island.export,
    package: pkg,
    tag,
    content,
    props,
    skipped
  };
  const types = walker.namedTypes();
  if (Object.keys(types).length > 0) {
    snapshot.types = types;
  }
  return JSON.stringify(snapshot, null, 2) + "\n";
}
function propsOf(ts, checker, component, runtime) {
  const calls = checker.getSignaturesOfType(component, ts.SignatureKind.Call);
  const constructs = checker.getSignaturesOfType(component, ts.SignatureKind.Construct);
  const instanceProperty = (name) => constructs.map((c) => checker.getReturnTypeOfSignature(c).getProperty(name)).find((p) => p !== void 0);
  if (runtime === "svelte") {
    const call2 = calls.find((s) => s.parameters.length === 2);
    if (call2) {
      return checker.getTypeOfSymbol(call2.parameters[1]);
    }
    const legacy = instanceProperty("$$prop_def");
    return legacy ? checker.getTypeOfSymbol(legacy) : void 0;
  }
  if (runtime === "vue") {
    const $props = instanceProperty("$props");
    if ($props) {
      return checker.getTypeOfSymbol($props);
    }
    const call2 = calls[calls.length - 1];
    return call2 && call2.parameters.length > 0 ? checker.getTypeOfSymbol(call2.parameters[0]) : void 0;
  }
  const call = [...calls].reverse().find((s) => !s.typeParameters?.length) ?? calls[calls.length - 1];
  if (call && call.parameters.length > 0) {
    return checker.getTypeOfSymbol(call.parameters[0]);
  }
  const construct = constructs[constructs.length - 1];
  if (construct) {
    const instance = checker.getReturnTypeOfSignature(construct);
    const props = instance.getProperty("props");
    if (props) {
      return checker.getTypeOfSymbol(props);
    }
  }
  return void 0;
}
function propertiesOf(ts, checker, props) {
  const seen = /* @__PURE__ */ new Map();
  const constituents = props.isUnion() ? props.types : [props];
  for (const type of constituents) {
    for (const property of checker.getPropertiesOfType(checker.getApparentType(type))) {
      const propertyType = checker.getTypeOfSymbol(property);
      const required = (property.flags & ts.SymbolFlags.Optional) === 0 && !includesUndefined(ts, propertyType);
      const entry = seen.get(property.getName());
      if (entry) {
        entry.required = entry.required && required;
        entry.symbols.push(property);
        entry.types.push(propertyType);
      } else {
        seen.set(property.getName(), { symbols: [property], required, types: [propertyType] });
      }
    }
  }
  return [...seen].map(([name, entry]) => ({
    name,
    symbols: entry.symbols,
    required: entry.required && entry.symbols.length === constituents.length,
    // Every member's type for it, not the first member's: one half of a union may declare it `never`.
    type: entry.types.length === 1 ? entry.types[0] : checker.getUnionType(entry.types)
  }));
}
var TypeWalker = class {
  constructor(ts, checker, runtime) {
    this.ts = ts;
    this.checker = checker;
    this.framework = FrameworkPackages[runtime] ?? [];
  }
  ts;
  checker;
  named = /* @__PURE__ */ new Map();
  names = /* @__PURE__ */ new Map();
  framework;
  /** Whether every declaration of a property lives in the framework or the default library. */
  isInherited(property) {
    const declarations = property.declarations ?? [];
    if (declarations.length === 0) {
      return false;
    }
    return declarations.every((d) => this.isFrameworkFile(d.getSourceFile().fileName));
  }
  namedTypes() {
    const out = {};
    for (const name of [...this.named.keys()].sort(compare)) {
      const type = this.named.get(name);
      if (type) {
        out[name] = type;
      }
    }
    return out;
  }
  /**
   * Serializes a type into the snapshot's kinds.
   * @param top Whether this is a prop's own type, where node and ref types are skipped rather than refused.
   */
  serialize(type, depth, top) {
    const { ts, checker } = this;
    if (depth > MaxDepth) {
      throw new Skipped("too-deep");
    }
    if (type.flags & ts.TypeFlags.Any) {
      throw new Skipped("any");
    }
    if (type.flags & ts.TypeFlags.TypeParameter) {
      const substitute = checker.getDefaultFromTypeParameter(type) ?? checker.getBaseConstraintOfType(type);
      if (!substitute || substitute === type || substitute.flags & ts.TypeFlags.Unknown) {
        throw new Skipped("generic", checker.typeToString(type));
      }
      return this.serialize(substitute, depth + 1, top);
    }
    const alias = type.aliasSymbol?.getName() ?? type.getSymbol()?.getName();
    if (alias && NodeTypeNames.has(alias) && this.isFrameworkOwned(type)) {
      throw new Skipped(alias === "Snippet" ? "snippet" : "node");
    }
    if (alias && RefTypeNames.has(alias) && this.isFrameworkOwned(type)) {
      throw new Skipped("ref");
    }
    if (type.isUnion()) {
      return this.serializeUnion(type, depth, top);
    }
    if (type.flags & ts.TypeFlags.Intersection) {
      const parts = type.types;
      if (parts.some((t) => t.flags & ts.TypeFlags.String)) {
        return { kind: "string" };
      }
    }
    if (type.flags & (ts.TypeFlags.String | ts.TypeFlags.TemplateLiteral)) {
      return { kind: "string" };
    }
    if (type.flags & ts.TypeFlags.Number) {
      return { kind: "number" };
    }
    if (type.flags & ts.TypeFlags.BigInt) {
      throw new Skipped("unsupported", "bigint");
    }
    if (type.flags & ts.TypeFlags.Boolean || type.flags & ts.TypeFlags.BooleanLiteral) {
      return { kind: "boolean" };
    }
    if (type.isStringLiteral()) {
      return { kind: "enum", base: "string", values: [type.value] };
    }
    if (type.isNumberLiteral()) {
      return { kind: "enum", base: "number", values: [type.value] };
    }
    if (type.flags & ts.TypeFlags.Unknown || type.flags & ts.TypeFlags.Never) {
      throw new Skipped("unsupported", checker.typeToString(type));
    }
    const symbol = type.getSymbol();
    if (symbol?.getName() === "Date" && this.isLibFile(symbol)) {
      return { kind: "date" };
    }
    if (checker.isArrayType(type) || checker.isTupleType(type)) {
      const args = checker.getTypeArguments(type);
      const element = args.length === 1 ? args[0] : checker.getUnionType([...args]);
      return { kind: "array", element: this.serialize(element, depth + 1, false) };
    }
    const calls = checker.getSignaturesOfType(type, ts.SignatureKind.Call);
    if (calls.length > 0) {
      if (!top) {
        throw new Skipped("unsupported", "a function inside another value");
      }
      return this.serializeCallback(calls[calls.length - 1], depth);
    }
    const index = checker.getIndexInfoOfType(type, ts.IndexKind.String);
    if (index && checker.getPropertiesOfType(type).length === 0) {
      return { kind: "record", value: this.serialize(index.type, depth + 1, false) };
    }
    if (type.flags & ts.TypeFlags.Object) {
      return this.serializeObject(type, depth);
    }
    throw new Skipped("unsupported", checker.typeToString(type));
  }
  serializeUnion(union, depth, top) {
    const { ts } = this;
    let nullable = false;
    const rest = [];
    for (const member of union.types) {
      if (member.flags & ts.TypeFlags.Null) {
        nullable = true;
      } else if (member.flags & (ts.TypeFlags.Undefined | ts.TypeFlags.Void)) {
      } else {
        rest.push(member);
      }
    }
    const withNull = (t) => nullable ? { ...t, nullable: true } : t;
    if (rest.length === 0) {
      throw new Skipped("unsupported", "null or undefined only");
    }
    if (rest.length === 1) {
      return withNull(this.serialize(rest[0], depth, top));
    }
    if (rest.every((t) => t.flags & ts.TypeFlags.BooleanLiteral)) {
      return withNull({ kind: "boolean" });
    }
    const booleans = rest.filter((t) => t.flags & ts.TypeFlags.BooleanLiteral);
    const remaining = rest.filter((t) => !(t.flags & ts.TypeFlags.BooleanLiteral));
    if (booleans.length === 2 && remaining.every((t) => this.isStringy(t) && !t.isStringLiteral())) {
      const inner = remaining.length === 1 ? this.serialize(remaining[0], depth, top) : this.serialize(this.checker.getUnionType(remaining), depth, top);
      return withNull(this.unionOf([{ kind: "boolean" }, inner]));
    }
    const literals = rest.filter((t) => t.isStringLiteral() || t.isNumberLiteral() || (t.flags & ts.TypeFlags.BooleanLiteral) !== 0);
    const others = rest.filter((t) => !literals.includes(t));
    if (literals.length > 0) {
      const opensWithString = others.length > 0 && others.every((t) => this.isStringy(t));
      if (others.length === 0 || opensWithString) {
        return withNull(this.enumOf(literals, opensWithString));
      }
      return withNull(this.unionOf([
        this.enumOf(literals, false),
        ...others.map((t) => this.serialize(t, depth, top))
      ]));
    }
    return withNull(this.unionOf(rest.map((t) => this.serialize(t, depth, top))));
  }
  /**
   * Literal types as one enum. Past MaxEnumValues the union is a vocabulary rather than a choice — a generated C#
   * enum of hundreds of members helps nobody — and it crosses as the string or number it is.
   */
  enumOf(literals, open) {
    const values = [...new Set(literals.map((t) => t.isStringLiteral() ? t.value : t.isNumberLiteral() ? t.value : this.checker.typeToString(t) === "true"))];
    if (values.every((v) => typeof v === "boolean")) {
      return { kind: "boolean" };
    }
    const base = values.every((v) => typeof v === "number") ? "number" : "string";
    if (values.length > MaxEnumValues) {
      return { kind: base };
    }
    values.sort((a, b) => typeof a === "number" && typeof b === "number" ? a - b : compare(String(a), String(b)));
    return open ? { kind: "enum", base, values, open: true } : { kind: "enum", base, values };
  }
  /** Kinds as one kind, or one union of the distinct ones, in an order that depends on content alone. */
  unionOf(kinds) {
    const flat = kinds.flatMap((k) => k.kind === "union" && !k.nullable ? k.of ?? [] : [k]);
    const distinct = [...new Map(flat.map((k) => [JSON.stringify(k), k])).values()];
    if (distinct.length === 1) {
      return distinct[0];
    }
    distinct.sort((a, b) => compare(a.kind, b.kind) || compare(JSON.stringify(a), JSON.stringify(b)));
    return { kind: "union", of: distinct };
  }
  /**
   * A callback's arguments and whether it returns anything.
   * @param skip Leading parameters that are not arguments — the event name of a Vue `$emit` overload.
   */
  serializeCallback(signature, depth, skip = 0) {
    const { ts, checker } = this;
    const args = signature.parameters.slice(skip).flatMap((parameter, index) => {
      const declaration = parameter.valueDeclaration;
      const type = checker.getTypeOfSymbol(parameter);
      if (declaration?.dotDotDotToken && checker.isTupleType(type)) {
        const tuple = type.target;
        return checker.getTypeArguments(type).map((element, k) => {
          const label = tuple.labeledElementDeclarations?.[k]?.name;
          return {
            name: argumentName(label && ts.isIdentifier(label) ? label.text : void 0, index + k),
            ...tuple.elementFlags[k] & ts.ElementFlags.Optional ? { optional: true } : {},
            type: this.argument(element, depth)
          };
        });
      }
      const optional = !!declaration && (!!declaration.questionToken || !!declaration.initializer);
      return [{
        name: argumentName(parameter.getName(), index),
        ...optional ? { optional: true } : {},
        type: this.argument(type, depth)
      }];
    });
    const result = { kind: "callback", args };
    const returned = checker.getReturnTypeOfSignature(signature);
    if (!(returned.flags & (ts.TypeFlags.Void | ts.TypeFlags.Undefined | ts.TypeFlags.Any | ts.TypeFlags.Unknown))) {
      result.returns = true;
    }
    return result;
  }
  /**
   * What an Angular output emits: described when it is a value the C# side can take, `unknown` when it is an object —
   * a change record whose `source` is the live component cannot cross, and walking it would describe the component.
   */
  payload(type) {
    const { ts, checker } = this;
    const symbol = type.getSymbol();
    const date = symbol?.getName() === "Date" && this.isLibFile(symbol);
    if (type.flags & ts.TypeFlags.Object && !date && !checker.isArrayType(type)) {
      return { kind: "unknown" };
    }
    return this.argument(type, 0);
  }
  /** A callback argument: an event stays an event (it never crosses), anything else is described if it can be. */
  argument(type, depth) {
    const name = type.aliasSymbol?.getName() ?? type.getSymbol()?.getName();
    if (name && /Event$/.test(name)) {
      return { kind: "event", name };
    }
    try {
      return this.serialize(type, depth + 1, false);
    } catch (error) {
      if (error instanceof Skipped) {
        return { kind: "unknown" };
      }
      throw error;
    }
  }
  serializeObject(type, depth) {
    const { ts, checker } = this;
    const symbol = type.aliasSymbol ?? type.getSymbol();
    const declared = symbol?.declarations?.[0];
    const anonymous = !symbol || symbol.getName() === "__type" || symbol.getName() === "__object";
    if (declared && this.isFrameworkFile(declared.getSourceFile().fileName)) {
      throw new Skipped("unsupported", checker.typeToString(type));
    }
    const reference = (type.flags & ts.TypeFlags.Object) !== 0 && (type.objectFlags & ts.ObjectFlags.Reference) !== 0;
    const generic = (type.aliasTypeArguments?.length ?? 0) > 0 || reference && checker.getTypeArguments(type).length > 0;
    if (!anonymous && !generic && symbol) {
      return { kind: "ref", name: this.nameFor(symbol, type, depth) };
    }
    return this.members(type, depth);
  }
  /** The name a named type is registered under: its own, suffixed when a different type already took it. */
  nameFor(symbol, type, depth) {
    const existing = this.names.get(symbol);
    if (existing) {
      return existing;
    }
    const base = symbol.getName();
    let name = base;
    for (let n = 2; this.named.has(name); n++) {
      name = `${base}${n}`;
    }
    this.names.set(symbol, name);
    this.named.set(name, null);
    this.named.set(name, this.members(type, depth));
    return name;
  }
  members(type, depth) {
    const { ts, checker } = this;
    const members = [];
    for (const property of checker.getPropertiesOfType(type)) {
      const propertyType = checker.getTypeOfSymbol(property);
      try {
        const type2 = this.serialize(propertyType, depth + 1, false);
        const doc = docOf(ts, checker, property);
        members.push({
          name: property.getName(),
          required: (property.flags & ts.SymbolFlags.Optional) === 0 && !includesUndefined(ts, propertyType),
          ...doc ? { doc } : {},
          type: type2
        });
      } catch (error) {
        if (!(error instanceof Skipped)) {
          throw error;
        }
      }
    }
    members.sort((a, b) => compare(a.name, b.name));
    return { kind: "object", members };
  }
  isStringLike(type) {
    const { ts } = this;
    if (type.flags & ts.TypeFlags.String) {
      return true;
    }
    return !!(type.flags & ts.TypeFlags.Intersection) && type.types.some((t) => t.flags & ts.TypeFlags.String);
  }
  /** A string, a string literal, a template literal type, or `string & {}`. */
  isStringy(type) {
    return this.isStringLike(type) || type.isStringLiteral() || (type.flags & this.ts.TypeFlags.TemplateLiteral) !== 0;
  }
  isFrameworkOwned(type) {
    const symbol = type.aliasSymbol ?? type.getSymbol();
    const file = symbol?.declarations?.[0]?.getSourceFile().fileName;
    return !file || this.isFrameworkFile(file);
  }
  isLibFile(symbol) {
    return (symbol.declarations ?? []).some((d) => /[\\/]lib\.[^\\/]*\.d\.ts$/.test(d.getSourceFile().fileName));
  }
  isFrameworkFile(fileName) {
    if (/[\\/]typescript[\\/]lib[\\/]lib\.[^\\/]*\.d\.ts$/.test(fileName) || /[\\/]lib\.[^\\/]*\.d\.ts$/.test(fileName)) {
      return true;
    }
    const owner = packageOfFile(fileName);
    return !!owner && this.framework.includes(owner);
  }
};
function probeLines(island, i) {
  const module = JSON.stringify(island.module);
  if (island.runtime === "lit" && isTag(island.export)) {
    return `import ${module};
export type __island${i} = HTMLElementTagNameMap[${JSON.stringify(island.export)}];
`;
  }
  return island.export === "default" ? `import __island${i} from ${module};
export { __island${i} };
` : `import { ${island.export.split(".")[0]} as __island${i} } from ${module};
export { __island${i} };
`;
}
function isTag(name) {
  return /^[a-z][a-z0-9._]*-[a-z0-9._-]*$/.test(name);
}
function importOf(ts, probe, i) {
  const name = `__island${i}`;
  return probe.statements.find((s) => ts.isImportDeclaration(s) && importedName(ts, s)?.text === name);
}
function probeNode(ts, probe, i) {
  const name = `__island${i}`;
  return importOf(ts, probe, i) ?? probe.statements.find((s) => ts.isTypeAliasDeclaration(s) && s.name.text === name);
}
function importedSymbol(ts, checker, declaration) {
  const binding = importedName(ts, declaration);
  const resolved = binding && checker.getSymbolAtLocation(binding);
  return resolved && resolved.flags & ts.SymbolFlags.Alias ? checker.getAliasedSymbol(resolved) : resolved;
}
function notFound(ts, program, island, what) {
  return moduleResolves(ts, program, island.module) ? new IslandError("export-not-found", `'${island.module}' has no ${what}.`) : new IslandError(
    "module-not-found",
    `'${island.module}' could not be resolved from the project \u2014 install it (npm install ${packageOf(island.module)}).`
  );
}
function extractLit(ts, program, checker, island, node, tagMap, probe) {
  const byTag = isTag(island.export);
  const walker = new TypeWalker(ts, checker, "lit");
  let instance;
  let element;
  if (node && ts.isTypeAliasDeclaration(node)) {
    instance = checker.getTypeFromTypeNode(node.type);
    element = instance.getSymbol();
  } else {
    element = importedSymbol(ts, checker, node);
    instance = element && element.flags & ts.SymbolFlags.Class ? checker.getDeclaredTypeOfSymbol(element) : void 0;
  }
  const label = `${island.module}#${island.export}`;
  if (byTag && (!element?.declarations?.length || walker.isInherited(element))) {
    if (!moduleResolves(ts, program, island.module)) {
      throw notFound(ts, program, island, "");
    }
    throw new IslandError(
      "lit-tag-unknown",
      `'${island.module}' registers no element named '${island.export}' \u2014 import the module that defines it.`
    );
  }
  if (!element?.declarations?.length) {
    throw notFound(ts, program, island, island.export === "default" ? "default export" : `export named '${island.export}'`);
  }
  if (!instance) {
    throw new IslandError("not-a-component", `'${label}' is not a custom element class.`);
  }
  const files = moduleFiles(ts, checker, probe, island.module);
  if (byTag && !registers(checker, tagMap, island.export, files)) {
    throw new IslandError(
      "lit-tag-unknown",
      `'${island.module}' does not register '${island.export}' \u2014 name the module that defines the element.`
    );
  }
  const tag = byTag ? island.export : tagOf(checker, tagMap, element, files);
  if (!tag) {
    throw new IslandError(
      "lit-tag-unknown",
      `Rask cannot tell which tag '${element.getName()}' registers \u2014 return it from Export: protected override string Export => "my-element";`
    );
  }
  const events = manifestEvents(island.module, element, tag);
  const props = [];
  const skipped = [];
  for (const property of checker.getPropertiesOfType(instance)) {
    const name = property.getName();
    if (walker.isInherited(property) || !isPublicField(ts, property) || /^(?:[_#]|__@)/.test(name)) {
      continue;
    }
    try {
      const type = walker.serialize(checker.getTypeOfSymbol(property), 0, true);
      const doc = docOf(ts, checker, property);
      props.push({ name, required: false, ...doc ? { doc } : {}, type });
    } catch (error) {
      if (error instanceof Skipped) {
        skipped.push(error.detail ? { name, reason: error.reason, detail: error.detail } : { name, reason: error.reason });
        continue;
      }
      throw error;
    }
  }
  for (const event of events) {
    props.push({
      name: `on-${event.name}`,
      wire: `@${event.name}`,
      required: false,
      type: { kind: "callback", args: [{ name: "event", type: { kind: "event", name: event.type } }] }
    });
  }
  return snapshotText("lit", island, packageInfo(island.module, element), tag, "none", props, skipped, walker);
}
function isPublicField(ts, symbol) {
  const declarations = symbol.declarations ?? [];
  if (declarations.length === 0 || symbol.flags & ts.SymbolFlags.Method) {
    return false;
  }
  const hasSetter = declarations.some((d) => ts.isSetAccessorDeclaration(d));
  const hidden = ts.ModifierFlags.Private | ts.ModifierFlags.Protected | ts.ModifierFlags.Static | ts.ModifierFlags.Readonly;
  return declarations.every((d) => !ts.isMethodDeclaration(d) && !ts.isMethodSignature(d) && !(ts.isGetAccessorDeclaration(d) && !hasSetter) && (ts.getCombinedModifierFlags(d) & hidden) === 0);
}
function tagOf(checker, tagMap, element, files) {
  if (!tagMap) {
    return void 0;
  }
  const tags = checker.getPropertiesOfType(checker.getTypeFromTypeNode(tagMap.type)).filter((entry) => declaredIn(entry, files) && checker.getTypeOfSymbol(entry).getSymbol() === element);
  return tags.length === 1 ? tags[0].getName() : void 0;
}
function registers(checker, tagMap, tag, files) {
  const entry = tagMap && checker.getPropertyOfType(checker.getTypeFromTypeNode(tagMap.type), tag);
  return !!entry && declaredIn(entry, files);
}
function declaredIn(symbol, files) {
  return (symbol.declarations ?? []).some((d) => files.has(d.getSourceFile()));
}
function moduleFiles(ts, checker, probe, module) {
  const files = /* @__PURE__ */ new Set();
  const fileOf = (specifier) => specifier ? checker.getSymbolAtLocation(specifier)?.declarations?.[0]?.getSourceFile() : void 0;
  const declaration = probe.statements.find((s) => ts.isImportDeclaration(s) && ts.isStringLiteral(s.moduleSpecifier) && s.moduleSpecifier.text === module);
  const root = fileOf(declaration?.moduleSpecifier);
  if (!root) {
    return files;
  }
  files.add(root);
  for (const statement of root.statements) {
    const referenced = ts.isImportDeclaration(statement) || ts.isExportDeclaration(statement) ? fileOf(statement.moduleSpecifier) : void 0;
    if (referenced) {
      files.add(referenced);
    }
  }
  return files;
}
function manifestEvents(module, element, tag) {
  const root = packageRoot(module, element);
  if (!root) {
    return [];
  }
  let manifest;
  try {
    const pkg = JSON.parse(fs.readFileSync(path.join(root, "package.json"), "utf8"));
    if (typeof pkg.customElements !== "string") {
      return [];
    }
    manifest = JSON.parse(fs.readFileSync(path.join(root, pkg.customElements), "utf8"));
  } catch {
    return [];
  }
  const declarations = (manifest.modules ?? []).flatMap((m) => m.declarations ?? []);
  const events = [];
  let declaration = declarations.find((d) => d.tagName === tag);
  for (let depth = 0; declaration && depth < 16; depth++) {
    for (const event of declaration.events ?? []) {
      if (typeof event.name === "string" && /^[^\s$]+$/.test(event.name) && !events.some((e) => e.name === event.name)) {
        events.push({ name: event.name, type: eventTypeName(event.type?.text) });
      }
    }
    const parent = declaration.superclass?.name;
    const current = declaration;
    declaration = parent ? declarations.find((d) => d.name === parent && d !== current) : void 0;
  }
  events.sort((a, b) => compare(a.name, b.name));
  return events;
}
function eventTypeName(text) {
  const head = typeof text === "string" ? text.split("<")[0].trim() : "";
  return /^[A-Za-z_$][\w$]*$/.test(head) ? head : "CustomEvent";
}
function packageRoot(module, symbol) {
  const name = packageOf(module);
  const file = symbol.declarations?.[0]?.getSourceFile().fileName.replace(/\\/g, "/");
  const at = file ? file.lastIndexOf(`/node_modules/${name}/`) : -1;
  return file && at >= 0 ? `${file.substring(0, at)}/node_modules/${name}` : void 0;
}
function extractAngular(ts, program, checker, island, declaration) {
  const target = importedSymbol(ts, checker, declaration);
  if (!target?.declarations?.length) {
    throw notFound(ts, program, island, island.export === "default" ? "default export" : `export named '${island.export}'`);
  }
  const label = `${island.module}#${island.export}`;
  const statics = checker.getTypeOfSymbol(target);
  const definition = checker.getPropertyOfType(statics, "\u0275cmp");
  if (!definition) {
    throw new IslandError("not-a-component", checker.getPropertyOfType(statics, "\u0275dir") ? `'${label}' is an Angular directive, not a component.` : `'${label}' is not an Angular component: it carries no compiled component definition.`);
  }
  const args = definitionArguments(ts, definition);
  if (!args) {
    throw new IslandError("not-a-component", `'${label}' carries a component definition Rask cannot read.`);
  }
  if (args[7] !== true) {
    throw new IslandError("not-standalone", `'${label}' is not a standalone component; Rask mounts standalone components.`);
  }
  const instance = checker.getDeclaredTypeOfSymbol(target);
  const walker = new TypeWalker(ts, checker, "angular");
  const props = [];
  const skipped = [];
  const { inputs, outputs } = inheritedMaps(ts, checker, target);
  for (const name of Object.keys(inputs).sort(compare)) {
    const input = inputs[name];
    const alias = typeof input === "string" ? input : isRecord(input) && typeof input.alias === "string" ? input.alias : name;
    const member = checker.getPropertyOfType(instance, name);
    if (!member) {
      continue;
    }
    try {
      const type = walker.serialize(inputType(ts, checker, statics, name, checker.getTypeOfSymbol(member)), 0, true);
      const doc = docOf(ts, checker, member);
      props.push({
        name,
        ...alias !== name ? { wire: alias } : {},
        required: isRecord(input) && input.required === true,
        ...doc ? { doc } : {},
        type
      });
    } catch (error) {
      if (error instanceof Skipped) {
        skipped.push(error.detail ? { name, reason: error.reason, detail: error.detail } : { name, reason: error.reason });
        continue;
      }
      throw error;
    }
  }
  for (const name of Object.keys(outputs).sort(compare)) {
    const alias = typeof outputs[name] === "string" && outputs[name].length > 0 ? outputs[name] : name;
    const member = checker.getPropertyOfType(instance, name);
    const payload = member ? emitterPayload(ts, checker, checker.getTypeOfSymbol(member)) : void 0;
    const silent = !payload || (payload.flags & (ts.TypeFlags.Void | ts.TypeFlags.Undefined)) !== 0;
    props.push({
      name: `on${alias[0].toUpperCase()}${alias.slice(1)}`,
      wire: `@${alias}`,
      required: false,
      type: { kind: "callback", args: silent ? [] : [{ name: "value", type: walker.payload(payload) }] }
    });
  }
  const content = Array.isArray(args[6]) && args[6].length > 0 ? "node" : "none";
  return snapshotText("angular", island, packageInfo(island.module, target), null, content, props, skipped, walker);
}
function inheritedMaps(ts, checker, target) {
  const chain = [];
  for (let symbol = target; symbol && chain.length < 16 && !chain.includes(symbol); ) {
    chain.push(symbol);
    const type = checker.getDeclaredTypeOfSymbol(symbol);
    symbol = type.isClassOrInterface() ? checker.getBaseTypes(type)[0]?.getSymbol() : void 0;
  }
  const inputs = /* @__PURE__ */ Object.create(null);
  const outputs = /* @__PURE__ */ Object.create(null);
  for (const symbol of chain.reverse()) {
    const own = symbol.exports?.get(ts.escapeLeadingUnderscores("\u0275cmp")) ?? symbol.exports?.get(ts.escapeLeadingUnderscores("\u0275dir"));
    const args = own && definitionArguments(ts, own);
    if (args && isRecord(args[3])) {
      Object.assign(inputs, args[3]);
    }
    if (args && isRecord(args[4])) {
      Object.assign(outputs, args[4]);
    }
  }
  return { inputs, outputs };
}
function inputType(ts, checker, statics, name, own) {
  const kind = own.aliasSymbol?.getName() ?? own.getSymbol()?.getName();
  const args = typeArgumentsOf(ts, checker, own);
  if ((kind === "InputSignal" || kind === "ModelSignal") && args.length > 0) {
    return args[0];
  }
  if (kind === "InputSignalWithTransform" && args.length > 1) {
    return args[1].flags & ts.TypeFlags.Unknown ? args[0] : args[1];
  }
  const accept = checker.getPropertyOfType(statics, `ngAcceptInputType_${name}`);
  const accepted = accept && checker.getTypeOfSymbol(accept);
  return accepted && !(accepted.flags & ts.TypeFlags.Unknown) ? accepted : own;
}
function emitterPayload(ts, checker, type) {
  const kind = type.aliasSymbol?.getName() ?? type.getSymbol()?.getName();
  return kind && ["EventEmitter", "OutputEmitterRef", "OutputRef", "ModelSignal"].includes(kind) ? typeArgumentsOf(ts, checker, type)[0] : void 0;
}
function typeArgumentsOf(ts, checker, type) {
  if (type.aliasTypeArguments?.length) {
    return type.aliasTypeArguments;
  }
  const reference = (type.flags & ts.TypeFlags.Object) !== 0 && (type.objectFlags & ts.ObjectFlags.Reference) !== 0;
  return reference ? checker.getTypeArguments(type) : [];
}
function definitionArguments(ts, definition) {
  const declaration = definition.declarations?.[0];
  const type = declaration && (ts.isPropertyDeclaration(declaration) || ts.isPropertySignature(declaration)) ? declaration.type : void 0;
  return type && ts.isTypeReferenceNode(type) && type.typeArguments ? type.typeArguments.map((argument) => literalOf(ts, argument)) : void 0;
}
function literalOf(ts, node) {
  if (ts.isLiteralTypeNode(node)) {
    const literal = node.literal;
    if (ts.isStringLiteral(literal)) {
      return literal.text;
    }
    return literal.kind === ts.SyntaxKind.TrueKeyword ? true : literal.kind === ts.SyntaxKind.FalseKeyword ? false : null;
  }
  if (ts.isTupleTypeNode(node)) {
    return node.elements.map((element) => literalOf(ts, ts.isNamedTupleMember(element) ? element.type : element));
  }
  if (ts.isTypeLiteralNode(node)) {
    const out = /* @__PURE__ */ Object.create(null);
    for (const member of node.members) {
      if (ts.isPropertySignature(member) && member.type && (ts.isIdentifier(member.name) || ts.isStringLiteral(member.name))) {
        out[member.name.text] = literalOf(ts, member.type);
      }
    }
    return out;
  }
  return null;
}
function isRecord(value) {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
function synthesizeEmits(ts, checker, component, walker, props, skipped) {
  for (const signature of emitSignatures(ts, checker, component)) {
    const event = signature.parameters[0] && checker.getTypeOfSymbol(signature.parameters[0]);
    const names = !event ? [] : event.isUnion() ? event.types : [event];
    for (const literal of names) {
      if (!literal.isStringLiteral() || literal.value.length === 0) {
        continue;
      }
      const name = "on" + literal.value[0].toUpperCase() + literal.value.slice(1);
      if (props.some((p) => p.name === name) || skipped.some((s) => s.name === name)) {
        continue;
      }
      props.push({ name, required: false, type: walker.serializeCallback(signature, 0, 1) });
    }
  }
}
function emitSignatures(ts, checker, component) {
  for (const construct of checker.getSignaturesOfType(component, ts.SignatureKind.Construct)) {
    const emit2 = checker.getReturnTypeOfSignature(construct).getProperty("$emit");
    if (emit2) {
      return checker.getSignaturesOfType(checker.getTypeOfSymbol(emit2), ts.SignatureKind.Call);
    }
  }
  const calls = checker.getSignaturesOfType(component, ts.SignatureKind.Call);
  const context = calls[calls.length - 1]?.parameters[1];
  const emit = context && checker.getNonNullableType(checker.getTypeOfSymbol(context)).getProperty("emit");
  return emit ? checker.getSignaturesOfType(checker.getTypeOfSymbol(emit), ts.SignatureKind.Call) : [];
}
function legacyEvents(ts, checker, component, props, skipped) {
  const events = svelteLegacyMember(ts, checker, component, props, "$$events_def", "$$events");
  if (!events) {
    return;
  }
  for (const event of checker.getPropertiesOfType(events)) {
    skipped.push({
      name: `on:${event.getName()}`,
      reason: "legacy-event",
      detail: checker.typeToString(checker.getTypeOfSymbol(event))
    });
  }
}
function svelteLegacyMember(ts, checker, component, props, instanceName, propsName) {
  for (const construct of checker.getSignaturesOfType(component, ts.SignatureKind.Construct)) {
    const member2 = checker.getReturnTypeOfSignature(construct).getProperty(instanceName);
    if (member2) {
      return checker.getNonNullableType(checker.getTypeOfSymbol(member2));
    }
  }
  const member = checker.getPropertyOfType(props, propsName);
  return member ? checker.getNonNullableType(checker.getTypeOfSymbol(member)) : void 0;
}
function contentOf(ts, checker, runtime, component, props, skipped) {
  if (skipped.some((s) => s.name === "children" && s.reason === "node")) {
    return "node";
  }
  if (runtime === "svelte") {
    const slots2 = svelteLegacyMember(ts, checker, component, props, "$$slot_def", "$$slots");
    return slots2 && checker.getPropertyOfType(slots2, "default") ? "node" : "none";
  }
  if (runtime !== "vue") {
    return "none";
  }
  for (const construct of checker.getSignaturesOfType(component, ts.SignatureKind.Construct)) {
    const slots2 = checker.getReturnTypeOfSignature(construct).getProperty("$slots");
    if (slots2 && checker.getTypeOfSymbol(slots2).getProperty("default")) {
      return "node";
    }
  }
  const calls = checker.getSignaturesOfType(component, ts.SignatureKind.Call);
  const context = calls[calls.length - 1]?.parameters[1];
  const slots = context && checker.getNonNullableType(checker.getTypeOfSymbol(context)).getProperty("slots");
  return slots && checker.getNonNullableType(checker.getTypeOfSymbol(slots)).getProperty("default") ? "node" : "none";
}
function argumentName(name, index) {
  return name && !name.startsWith("__") ? name : `arg${index}`;
}
function importedName(ts, declaration) {
  const clause = declaration?.importClause;
  if (!clause) {
    return void 0;
  }
  if (clause.name) {
    return clause.name;
  }
  const bindings = clause.namedBindings;
  return bindings && ts.isNamedImports(bindings) ? bindings.elements[0]?.name : void 0;
}
function moduleResolves(ts, program, module) {
  return program.getSourceFiles().some((file) => {
    const owner = packageOfFile(file.fileName);
    return owner !== void 0 && owner === packageOf(module);
  });
}
function packageOf(module) {
  const parts = module.split("/");
  return module.startsWith("@") ? parts.slice(0, 2).join("/") : parts[0];
}
function packageOfFile(fileName) {
  const normalized = fileName.replace(/\\/g, "/");
  const at = normalized.lastIndexOf("/node_modules/");
  if (at < 0) {
    return void 0;
  }
  const rest = normalized.substring(at + "/node_modules/".length).split("/");
  return rest[0].startsWith("@") ? `${rest[0]}/${rest[1]}` : rest[0];
}
function packageInfo(module, symbol) {
  const name = packageOf(module);
  const file = symbol.declarations?.[0]?.getSourceFile().fileName.replace(/\\/g, "/");
  if (file) {
    const at = file.lastIndexOf(`/node_modules/${name}/`);
    if (at >= 0) {
      try {
        const manifest = JSON.parse(fs.readFileSync(file.substring(0, at) + `/node_modules/${name}/package.json`, "utf8"));
        return { name, version: typeof manifest.version === "string" ? manifest.version : null };
      } catch {
      }
    }
  }
  return { name, version: null };
}
function includesUndefined(ts, type) {
  return type.isUnion() && type.types.some((t) => t.flags & (ts.TypeFlags.Undefined | ts.TypeFlags.Void));
}
function docOf(ts, checker, symbol) {
  const text = ts.displayPartsToString(symbol.getDocumentationComment(checker)).replace(/\r\n?/g, "\n").split("\n").map((line) => line.trim()).join("\n").trim();
  return text.length > 0 ? text : void 0;
}
function defaultOf(symbol) {
  const tag = symbol.getJsDocTags().find((t) => t.name === "default" || t.name === "defaultValue");
  const text = tag?.text?.map((part) => part.text).join("").trim();
  return text && text.length > 0 ? text : void 0;
}
function compare(a, b) {
  return a < b ? -1 : a > b ? 1 : 0;
}
main();
