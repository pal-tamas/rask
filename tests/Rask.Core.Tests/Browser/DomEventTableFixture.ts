// Script fixture for the event table every page downloads (src/Rask.Core/Resources/generated/rask-dom-events.ts), put together as
// the runtime does it. The C# test (DomEventTableTests) holds it to MDN's data and to the C# types that read it.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {domEvents, domFields} from "../../../src/Rask.Core/Resources/generated/rask-dom-events.js";

const fields: Record<string, unknown> = {};
for (const name of [...domEvents.map(row => row[1]), "DataTransfer", "Touch"]) fields[name] = domFields(name);

report({events: domEvents, fields, unknown: domFields("NoSuchEvent"), again: domFields("MouseEvent") === domFields("MouseEvent")});
