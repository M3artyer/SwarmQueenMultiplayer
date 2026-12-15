import argparse
from pathlib import Path

import dnfile
from dncil.cil.body.reader import read_method_body_from_bytes
from dncil.clr.token import StringToken, Token


def split_names(value):
    return {item.strip().lower() for item in value.split(",") if item.strip()}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("assembly")
    parser.add_argument("--types", default="")
    parser.add_argument("--methods", default="")
    args = parser.parse_args()

    type_names = split_names(args.types)
    method_names = split_names(args.methods)
    pe = dnfile.dnPE(str(Path(args.assembly)))
    tables = pe.net.mdtables

    def resolve_token(token):
        try:
            rid = token.rid
            table = int(token.table)
            if table == 0x70:
                return repr(pe.net.user_strings.get(rid).value)
            if table == 0x0A:
                return str(tables.MemberRef.rows[rid - 1].Name)
            if table in (0x06, 0x2B):
                rows = tables.MethodDef if table == 0x06 else tables.MethodSpec
                row = rows.rows[rid - 1] if hasattr(rows, "rows") else rows[rid - 1]
                if table == 0x2B:
                    row = row.Method.row
                return str(row.Name)
            if table == 0x04:
                return str(tables.Field.rows[rid - 1].Name)
            if table in (0x01, 0x02):
                rows = tables.TypeRef if table == 0x01 else tables.TypeDef
                row = rows.rows[rid - 1] if hasattr(rows, "rows") else rows[rid - 1]
                return str(row.TypeName)
        except Exception:
            pass
        return None

    def format_operand(instruction):
        value = instruction.operand
        if instruction.opcode is None or value is None:
            return ""
        if isinstance(value, str):
            return repr(value)
        if isinstance(value, (int, float)):
            return str(value)
        if isinstance(value, StringToken):
            try:
                return repr(pe.net.user_strings.get(value.rid).value)
            except Exception:
                return str(value)
        if isinstance(value, Token):
            return resolve_token(value) or f"token(0x{value.value:X})"
        if hasattr(value, "value"):
            return str(value.value)
        return str(value)

    for type_def in pe.net.mdtables.TypeDef:
        type_name = str(type_def.TypeName)
        if type_names and type_name.lower() not in type_names:
            continue
        for method_index in type_def.MethodList:
            method = method_index.row
            if method_names and str(method.Name).lower() not in method_names:
                continue
            print("\n" + "=" * 72)
            print(f"[{type_name}] {method.Name}  RVA=0x{int(method.Rva):X}")
            print("=" * 72)
            if not int(method.Rva):
                continue
            try:
                offset = pe.get_offset_from_rva(int(method.Rva))
                raw = pe.__data__[offset:offset + 65536]
                body = read_method_body_from_bytes(raw)
                for instruction in body.instructions:
                    opcode = instruction.opcode.name if instruction.opcode else "?"
                    print(f"IL_{instruction.offset:04X}: {opcode:<14} {format_operand(instruction)}")
            except Exception as error:
                print(f"  <error> {type(error).__name__} {error}")


if __name__ == "__main__":
    main()
