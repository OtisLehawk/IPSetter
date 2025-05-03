//
//  StatsView.swift
//  IPSetter
//
//  Created by Otis Lehawk on 9/23/23.
//

import SwiftUI

struct StatsView: View {
    @Binding var isStatsViewVisible: Bool
    @Binding var resetCounters: Bool

    var totalTimesUsed: Int
    var keystrokesSaved: Int
    @State private var isResetConfirmationVisible = false

    
    var body: some View {
        VStack {
            Text("Stats For Nerds!")
                .font(.title)
                .fontWeight(.bold)
                .foregroundColor(Color.green)
                .padding(.bottom)

            Text("Total Times Used: \(totalTimesUsed)")
                .multilineTextAlignment(.trailing)
            Text("Keystrokes Saved: \(keystrokesSaved)")
                .multilineTextAlignment(.trailing)
            HStack {
                Button("Reset Counters") {
                    isResetConfirmationVisible.toggle()
                }
                .background(Color(.displayP3, red: 1.0, green: 0.0, blue: 0.0))
                
                
                Button("Close") {
                    // Set the state variable to close the StatsView window
                    isStatsViewVisible = false
                }
                .background(Color(.displayP3, red: 0.0, green: 0.0, blue: 1.0))
            }

        }
        .padding()
        .frame(width: 300, height: 150)
        .alert(isPresented: $isResetConfirmationVisible) {
                    Alert(
                        title: Text("Reset Counters"),
                        message: Text("Are you sure you want to reset the counters?"),
                        primaryButton: .destructive(Text("Reset")) {
                            // Notify the parent view to reset counters
                            resetCounters.toggle()
                        },
                        secondaryButton: .cancel()
                    )
                }
    }
}

struct StatsView_Previews: PreviewProvider {
    @State static var isStatsViewVisible = false // Create a State property
    @State static var resetCounters = false // Create a State property for resetCounters

    static var previews: some View {
        StatsView(isStatsViewVisible: $isStatsViewVisible, resetCounters: $resetCounters, totalTimesUsed: 0, keystrokesSaved: 0) // Provide dummy values here
    }
}
