//
//  PresetsView.swift
//  IPSetter
//

import SwiftUI

// Adds, changes and removes presets. Nothing is kept until Save is pressed.
struct PresetsView: View {
    @Binding var presets: [Preset]

    @Environment(\.dismiss) private var dismiss
    @State private var rows: [Preset]
    @State private var error: String?

    init(presets: Binding<[Preset]>) {
        _presets = presets
        _rows = State(initialValue: presets.wrappedValue)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Preset IPs").font(.headline)

            HStack {
                Text("IP Address").frame(width: 140, alignment: .leading)
                Text("Description (optional)")
            }
            .foregroundColor(.secondary)

            ScrollView {
                VStack(spacing: 6) {
                    ForEach($rows) { $row in
                        HStack {
                            TextField("IP Address", text: $row.ip)
                                .frame(width: 140)
                            TextField("Description", text: $row.description)
                            Button {
                                let id = row.id
                                rows.removeAll { $0.id == id }
                            } label: {
                                Image(systemName: "minus.circle").foregroundColor(.red)
                            }
                            .buttonStyle(.plain)
                            .help("Remove this preset")
                        }
                        .textFieldStyle(.roundedBorder)
                    }
                }
                .padding(2)
            }
            .frame(height: 200)

            HStack {
                Button("Add") { rows.append(Preset()) }
                Button("Restore defaults") { rows = Preset.defaults }
                Spacer()
                Button("Cancel") { dismiss() }
                    .keyboardShortcut(.cancelAction)
                Button("Save") { save() }
                    .buttonStyle(.borderedProminent)
                    .tint(.blue)
            }
        }
        .padding()
        .frame(width: 440)
        .alert("Error", isPresented: Binding(get: { error != nil }, set: { if !$0 { error = nil } })) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(error ?? "")
        }
    }

    private func save() {
        do {
            let checked = try Preset.check(rows)
            Preset.save(checked)
            presets = checked
            dismiss()
        } catch {
            self.error = (error as? InputError)?.message ?? error.localizedDescription
        }
    }
}
